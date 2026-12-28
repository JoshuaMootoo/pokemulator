/* Flat C API over the mGBA core, consumed from C# through P/Invoke.
 * One nz_emu is one running game. Not thread safe: call it from one thread. */
#ifndef NUZCORE_H
#define NUZCORE_H

#include <stddef.h>
#include <stdint.h>

#define NZ_API __attribute__((visibility("default")))

/* The largest screen. Game Boy games are 160x144. */
#define NZ_MAX_WIDTH 256
#define NZ_MAX_HEIGHT 224
#define NZ_SAMPLE_RATE 32768

typedef struct nz_emu nz_emu;

/* Loads a GBA, Game Boy or Game Boy Color ROM. save_path is the battery save, created if missing. NULL on failure. */
NZ_API nz_emu* nz_open(const char* rom_path, const char* save_path);
NZ_API void nz_close(nz_emu* emu);
NZ_API void nz_reset(nz_emu* emu);

/* Runs one video frame. Keys use the GBA order: A B Select Start Right Left Up Down R L. */
NZ_API void nz_run_frame(nz_emu* emu, uint32_t keys);

/* The screen size, fixed for each game. */
NZ_API int32_t nz_width(nz_emu* emu);
NZ_API int32_t nz_height(nz_emu* emu);

/* Frames per second. */
NZ_API double nz_frame_rate(nz_emu* emu);

/* Width x height pixels, bytes R G B A, no padding. Valid until nz_close. */
NZ_API const uint32_t* nz_video(nz_emu* emu);

/* Moves up to max_frames interleaved stereo frames into out. Returns how many. */
NZ_API int32_t nz_read_audio(nz_emu* emu, int16_t* out, int32_t max_frames);

/* Copies emulated memory without side effects on the game. On the Game Boy, bits 16 and up of an address pick the bank,
 * such as 0x034000 for the start of ROM bank 3. */
NZ_API void nz_read_memory(nz_emu* emu, uint32_t address, uint8_t* out, int32_t length);

/* Changes emulated memory between frames. */
NZ_API void nz_write_memory(nz_emu* emu, uint32_t address, const uint8_t* data, int32_t length);

NZ_API int32_t nz_save_state(nz_emu* emu, const char* path);
NZ_API int32_t nz_load_state(nz_emu* emu, const char* path);

#endif
