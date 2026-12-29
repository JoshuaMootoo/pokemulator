/* The same C API as nuzcore.h, over melonDS instead of mGBA. */
#include "../nuzcore.h"

#include <algorithm>
#include <cstdio>
#include <cstring>
#include <ctime>
#include <filesystem>
#include <memory>
#include <string>
#include <vector>

#include "Args.h"
#include "GPU3D_Soft.h"
#include "NDS.h"
#include "NDSCart.h"
#include "Savestate.h"
#include "save_listener.h"

using namespace melonDS;

namespace {

constexpr int Width = 256, ScreenHeight = 192;
constexpr double FrameRate = 33513982.0 / (355 * 263 * 6);
constexpr uint32_t MainMemory = 0x02000000, MainMemoryEnd = 0x03000000;
constexpr uint32_t AllKeys = 0xFFF;

/* A game writes its save in many small pieces. Waiting for a pause avoids rewriting the file for each. */
constexpr int FramesBeforeSaving = 30;

/* Windows would otherwise not read paths as UTF-8, and fail on names such as "Pokémon". */
FILE* open_file(const std::string& path, const char* mode) {
#ifdef _WIN32
	return _wfopen(std::filesystem::u8path(path).c_str(), std::filesystem::u8path(mode).c_str());
#else
	return fopen(path.c_str(), mode);
#endif
}

std::vector<uint8_t> read_file(const char* path) {
	std::vector<uint8_t> bytes;
	if (FILE* file = open_file(path, "rb")) {
		fseek(file, 0, SEEK_END);
		long length = ftell(file);
		rewind(file);
		bytes.resize(length > 0 ? (size_t) length : 0);
		if (fread(bytes.data(), 1, bytes.size(), file) != bytes.size()) {
			bytes.clear();
		}
		fclose(file);
	}
	return bytes;
}

/* Swaps the file in with one rename, so being closed part way cannot leave half a save. */
bool write_file(const std::string& path, const void* data, size_t length) {
	std::string temporary = path + ".tmp";
	FILE* file = open_file(temporary, "wb");
	if (!file) {
		return false;
	}
	bool ok = fwrite(data, 1, length, file) == length;
	ok = fclose(file) == 0 && ok;
	std::error_code error;
	if (ok) {
		std::filesystem::rename(std::filesystem::u8path(temporary), std::filesystem::u8path(path), error);
	}
	return ok && !error;
}

} // namespace

struct nz_emu final : SaveListener {
	std::unique_ptr<NDS> nds;
	std::string save_path;
	std::string rom_name;
	uint32_t pixels[Width * ScreenHeight * 2] {};
	int unsaved_frames = -1; /* Since the last write to save memory, or -1 if the file is up to date. */

	void save_changed() override { unsaved_frames = 0; }

	bool flush_save() {
		if (unsaved_frames < 0) {
			return true;
		}
		if (!write_file(save_path, nds->GetNDSSave(), nds->GetNDSSaveLength())) {
			return false;
		}
		unsaved_frames = -1;
		return true;
	}

	void set_clock() {
		time_t now = time(nullptr);
		tm local {};
#ifdef _WIN32
		localtime_s(&local, &now);
#else
		localtime_r(&now, &local);
#endif
		nds->RTC.SetDateTime(local.tm_year + 1900, local.tm_mon + 1, local.tm_mday, local.tm_hour, local.tm_min, local.tm_sec);
	}
};

extern "C" {

nz_emu* nz_open(const char* rom_path, const char* save_path) {
	FILE* file = open_file(rom_path, "rb");
	if (!file) {
		return nullptr;
	}
	fseek(file, 0, SEEK_END);
	long length = ftell(file);
	rewind(file);
	std::unique_ptr<u8[]> rom;
	if (length >= 0x200 && length <= 0x20000000) {
		rom.reset(new (std::nothrow) u8[(size_t) length]);
	}
	bool ok = rom && fread(rom.get(), 1, (size_t) length, file) == (size_t) length;
	fclose(file);
	if (!ok) {
		return nullptr;
	}

	auto emu = std::make_unique<nz_emu>();
	emu->save_path = save_path;
	emu->rom_name = "game.nds";

	auto cart = NDSCart::ParseROM(std::move(rom), (u32) length, static_cast<SaveListener*>(emu.get()));
	if (!cart) {
		return nullptr;
	}

	NDSArgs args;
	args.OutputSampleRate = NZ_SAMPLE_RATE;
	args.Interpolation = AudioInterpolation::None;
	/* Fast memory relies on catching memory faults, which the .NET runtime also does. */
	args.JIT = JITArgs { 32, true, true, false };
	auto renderer = std::make_unique<SoftRenderer>();
	SoftRenderer* software = renderer.get();
	args.Renderer3D = std::move(renderer);
	emu->nds = std::make_unique<NDS>(std::move(args), static_cast<SaveListener*>(emu.get()));
	software->SetThreaded(true, emu->nds->GPU);

	emu->nds->SetNDSCart(std::move(cart));
	std::vector<uint8_t> save = read_file(save_path);
	if (!save.empty()) {
		emu->nds->SetNDSSave(save.data(), (u32) save.size());
	} else if (emu->nds->GetNDSSaveLength() > 0) {
		emu->unsaved_frames = 0;
		/* Refuse to run rather than let someone play a game that cannot save. */
		if (!emu->flush_save()) {
			return nullptr;
		}
	}
	emu->unsaved_frames = -1;
	nz_reset(emu.get());
	return emu.release();
}

void nz_close(nz_emu* emu) {
	if (!emu) {
		return;
	}
	emu->flush_save();
	delete emu;
}

void nz_reset(nz_emu* emu) {
	emu->flush_save();
	emu->nds->Reset();
	emu->nds->SetupDirectBoot(emu->rom_name);
	emu->set_clock();
	emu->nds->Start();
}

void nz_run_frame(nz_emu* emu, uint32_t keys) {
	NDS& nds = *emu->nds;
	emu->set_clock(); /* Otherwise the console's clock would run ahead while the game is sped up. */
	nds.SetKeyMask(~keys & AllKeys);
	nds.RunFrame();
	for (int screen = 0; screen < 2; ++screen) {
		const u32* from = nds.GPU.Framebuffer[nds.GPU.FrontBuffer][screen].get();
		uint32_t* to = emu->pixels + screen * Width * ScreenHeight;
		if (!from) {
			continue;
		}
		for (int i = 0; i < Width * ScreenHeight; ++i) {
			u32 bgr = from[i];
			to[i] = 0xFF000000u | (bgr & 0xFF) << 16 | (bgr & 0xFF00) | (bgr >> 16 & 0xFF);
		}
	}
	if (emu->unsaved_frames >= 0 && ++emu->unsaved_frames > FramesBeforeSaving) {
		emu->flush_save();
	}
}

void nz_touch(nz_emu* emu, int32_t x, int32_t y) {
	if (x < 0 || y < 0) {
		emu->nds->ReleaseScreen();
	} else {
		emu->nds->TouchScreen((u16) std::min(x, Width - 1), (u16) std::min(y, ScreenHeight - 1));
	}
}

int32_t nz_width(nz_emu*) {
	return Width;
}

int32_t nz_height(nz_emu*) {
	return ScreenHeight * 2;
}

double nz_frame_rate(nz_emu*) {
	return FrameRate;
}

const uint32_t* nz_video(nz_emu* emu) {
	return emu->pixels;
}

int32_t nz_read_audio(nz_emu* emu, int16_t* out, int32_t max_frames) {
	return emu->nds->SPU.ReadOutput(out, max_frames);
}

void nz_read_memory(nz_emu* emu, uint32_t address, uint8_t* out, int32_t length) {
	const NDS& nds = *emu->nds;
	for (int32_t i = 0; i < length; ++i) {
		uint32_t at = address + (uint32_t) i;
		out[i] = at >= MainMemory && at < MainMemoryEnd ? nds.MainRAM[at & nds.MainRAMMask] : 0;
	}
}

void nz_write_memory(nz_emu* emu, uint32_t address, const uint8_t* data, int32_t length) {
	NDS& nds = *emu->nds;
	for (int32_t i = 0; i < length; ++i) {
		uint32_t at = address + (uint32_t) i;
		if (at >= MainMemory && at < MainMemoryEnd) {
			/* Code there may already have been translated. */
			nds.JIT.CheckAndInvalidate<0, ARMJIT_Memory::memregion_MainRAM>(at);
			nds.MainRAM[at & nds.MainRAMMask] = data[i];
		}
	}
}

int32_t nz_save_state(nz_emu* emu, const char* path) {
	Savestate state;
	if (state.Error || !emu->nds->DoSavestate(&state) || state.Error) {
		return 0;
	}
	state.Finish();
	return write_file(path, state.Buffer(), state.Length());
}

int32_t nz_load_state(nz_emu* emu, const char* path) {
	std::vector<uint8_t> bytes = read_file(path);
	if (bytes.empty()) {
		return 0;
	}
	/* Loading changes the game as it reads, so keep a way back in case the file turns out to be bad. */
	Savestate before;
	if (before.Error || !emu->nds->DoSavestate(&before) || before.Error) {
		return 0;
	}
	before.Finish();

	Savestate state(bytes.data(), (u32) bytes.size(), false);
	bool ok = !state.Error && emu->nds->DoSavestate(&state) && !state.Error;
	if (!ok) {
		Savestate back(before.Buffer(), before.Length(), false);
		emu->nds->DoSavestate(&back);
		return 0;
	}
	emu->set_clock();
	return 1;
}

} // extern "C"
