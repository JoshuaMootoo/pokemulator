#include "nuzcore.h"

#include <fcntl.h>
#include <stdlib.h>
#include <string.h>

#include <mgba/core/blip_buf.h>
#include <mgba/core/config.h>
#include <mgba/core/core.h>
#include <mgba/core/log.h>
#include <mgba/core/serialize.h>
#include <mgba/internal/defines.h>
#include <mgba/internal/gb/gb.h>
#include <mgba-util/vfs.h>

#define AUDIO_BUFFER 2048

struct nz_emu {
	struct mCore* core;
	bool banked;
	unsigned width;
	unsigned height;
	color_t raw[NZ_MAX_WIDTH * NZ_MAX_HEIGHT];
	uint32_t pixels[NZ_MAX_WIDTH * NZ_MAX_HEIGHT];
};

static void silent_log(struct mLogger* logger, int category, enum mLogLevel level, const char* format, va_list args) {
	(void) logger; (void) category; (void) level; (void) format; (void) args;
}

static struct mLogger silent_logger = { .log = silent_log };

nz_emu* nz_open(const char* rom_path, const char* save_path) {
	mLogSetDefaultLogger(&silent_logger);

	struct VFile* rom = VFileOpen(rom_path, O_RDONLY);
	if (!rom) {
		return NULL;
	}
	enum mPlatform platform = mCoreIsCompatible(rom);
	if (platform != mPLATFORM_GBA && platform != mPLATFORM_GB) {
		rom->close(rom);
		return NULL;
	}

	struct mCore* core = mCoreCreate(platform);
	nz_emu* emu = calloc(1, sizeof(*emu));
	if (!core || !emu || !core->init(core)) {
		free(emu);
		rom->close(rom);
		return NULL;
	}
	emu->core = core;
	emu->banked = platform == mPLATFORM_GB;

	mCoreInitConfig(core, NULL);
	mCoreConfigSetDefaultIntValue(&core->config, "sgb.borders", 0);
	core->opts.useBios = false;
	core->opts.skipBios = true;
	core->opts.volume = 0x100;
	core->loadConfig(core, &core->config);
	core->setVideoBuffer(core, emu->raw, NZ_MAX_WIDTH);
	core->setAudioBufferSize(core, AUDIO_BUFFER);

	/* The core owns both files from here and closes them in unloadROM. */
	if (!core->loadROM(core, rom)) {
		rom->close(rom);
		mCoreConfigDeinit(&core->config);
		core->deinit(core);
		free(emu);
		return NULL;
	}
	struct VFile* save = VFileOpen(save_path, O_CREAT | O_RDWR);
	if (!save || !core->loadSave(core, save)) {
		/* Refuse to run rather than let someone play a game that cannot save. */
		if (save) {
			save->close(save);
		}
		nz_close(emu);
		return NULL;
	}

	nz_reset(emu);
	core->desiredVideoDimensions(core, &emu->width, &emu->height);
	return emu;
}

void nz_close(nz_emu* emu) {
	if (!emu) {
		return;
	}
	mCoreConfigDeinit(&emu->core->config);
	emu->core->unloadROM(emu->core);
	emu->core->deinit(emu->core);
	free(emu);
}

void nz_reset(nz_emu* emu) {
	struct mCore* core = emu->core;
	core->reset(core);
	for (int ch = 0; ch < 2; ++ch) {
		blip_set_rates(core->getAudioChannel(core, ch), core->frequency(core), NZ_SAMPLE_RATE);
	}
}

void nz_run_frame(nz_emu* emu, uint32_t keys) {
	emu->core->setKeys(emu->core, keys & 0x3FF);
	emu->core->runFrame(emu->core);
	/* mGBA leaves the top byte clear, which Android would treat as transparent. */
	for (unsigned y = 0; y < emu->height; ++y) {
		for (unsigned x = 0; x < emu->width; ++x) {
			emu->pixels[y * emu->width + x] = emu->raw[y * NZ_MAX_WIDTH + x] | 0xFF000000u;
		}
	}
}

int32_t nz_width(nz_emu* emu) {
	return (int32_t) emu->width;
}

int32_t nz_height(nz_emu* emu) {
	return (int32_t) emu->height;
}

double nz_frame_rate(nz_emu* emu) {
	return (double) emu->core->frequency(emu->core) / emu->core->frameCycles(emu->core);
}

const uint32_t* nz_video(nz_emu* emu) {
	return emu->pixels;
}

int32_t nz_read_audio(nz_emu* emu, int16_t* out, int32_t max_frames) {
	struct blip_t* left = emu->core->getAudioChannel(emu->core, 0);
	struct blip_t* right = emu->core->getAudioChannel(emu->core, 1);
	int32_t available = blip_samples_avail(left);
	if (available > max_frames) {
		available = max_frames;
	}
	blip_read_samples(left, out, available, 1);
	blip_read_samples(right, out + 1, available, 1);
	return available;
}

/* -1 is whichever bank the game has switched in, and the only choice on the GBA. */
static int segment_of(const nz_emu* emu, uint32_t address) {
	if (!emu->banked) {
		return -1;
	}
	int segment = (int) (address >> 16);
	/* The second half of work RAM has no bank 0. The console gives bank 1 instead. */
	bool upper_ram = (address & 0xF000) == GB_BASE_WORKING_RAM_BANK1;
	return upper_ram && segment == 0 ? 1 : segment;
}

static uint32_t offset_of(const nz_emu* emu, uint32_t address) {
	return emu->banked ? address & 0xFFFF : address;
}

/* Finds a byte of a Game Boy cartridge's save memory. The game keeps it locked and mostly switched out, so going
 * through the address space would miss it. NULL if the address is somewhere else. */
static uint8_t* save_memory(const nz_emu* emu, int segment, uint32_t address) {
	if (!emu->banked || address < GB_BASE_EXTERNAL_RAM || address >= GB_BASE_EXTERNAL_RAM + GB_SIZE_EXTERNAL_RAM) {
		return NULL;
	}
	struct GB* gb = emu->core->board;
	size_t offset = (size_t) segment * GB_SIZE_EXTERNAL_RAM + (address - GB_BASE_EXTERNAL_RAM);
	return gb->memory.sram && offset < gb->sramSize ? &gb->memory.sram[offset] : NULL;
}

void nz_read_memory(nz_emu* emu, uint32_t address, uint8_t* out, int32_t length) {
	int segment = segment_of(emu, address);
	address = offset_of(emu, address);
	for (int32_t i = 0; i < length; ++i) {
		uint8_t* saved = save_memory(emu, segment, address + (uint32_t) i);
		out[i] = saved ? *saved : (uint8_t) emu->core->rawRead8(emu->core, address + (uint32_t) i, segment);
	}
}

void nz_write_memory(nz_emu* emu, uint32_t address, const uint8_t* data, int32_t length) {
	int segment = segment_of(emu, address);
	address = offset_of(emu, address);
	for (int32_t i = 0; i < length; ++i) {
		uint8_t* saved = save_memory(emu, segment, address + (uint32_t) i);
		if (saved) {
			*saved = data[i];
			((struct GB*) emu->core->board)->sramDirty |= mSAVEDATA_DIRT_NEW;
		} else {
			emu->core->rawWrite8(emu->core, address + (uint32_t) i, segment, data[i]);
		}
	}
}

int32_t nz_save_state(nz_emu* emu, const char* path) {
	struct VFile* file = VFileOpen(path, O_CREAT | O_TRUNC | O_RDWR);
	if (!file) {
		return 0;
	}
	bool ok = mCoreSaveStateNamed(emu->core, file, SAVESTATE_SAVEDATA | SAVESTATE_RTC);
	return file->close(file) && ok;
}

int32_t nz_load_state(nz_emu* emu, const char* path) {
	struct VFile* file = VFileOpen(path, O_RDONLY);
	if (!file) {
		return 0;
	}
	bool ok = mCoreLoadStateNamed(emu->core, file, SAVESTATE_SAVEDATA | SAVESTATE_RTC);
	file->close(file);
	return ok;
}
