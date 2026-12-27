/* Script format, at 0x08800000: { u32 frame, u32 address, u32 length, data padded to 4 bytes }...
 * sorted by frame, ending with frame 0xFFFFFFFF. */
typedef unsigned char u8;
typedef unsigned short u16;
typedef unsigned int u32;

#define REG16(a) (*(volatile u16*) (a))
#define REG32(a) (*(volatile u32*) (a))
#define FLASH ((volatile u8*) 0x0E000000)

static void flash_command(u8 command) {
	FLASH[0x5555] = 0xAA;
	FLASH[0x2AAA] = 0x55;
	FLASH[0x5555] = command;
}

static void flash_write(u32 offset, u8 value) {
	flash_command(0xA0);
	FLASH[offset] = value;
}

__attribute__((section(".entry"), noreturn)) void main(void) {
	const u32* script = (const u32*) 0x08800000;
	u32 frame = 0;
	int saved = 0;

	REG16(0x04000000) = 0x0403; /* Mode 3, background 2 on */

	/* A quiet square wave on channel 2 */
	REG16(0x04000084) = 0x0080;
	REG16(0x04000080) = 0x2277;
	REG16(0x04000082) = 0x0002;
	REG16(0x04000068) = 0x4080;
	REG16(0x0400006C) = 0x8600;

	for (;;) {
		while (REG16(0x04000006) >= 160);
		while (REG16(0x04000006) < 160);

		while (script[0] <= frame) {
			volatile u8* to = (volatile u8*) script[1];
			const u8* from = (const u8*) &script[3];
			for (u32 i = 0; i < script[2]; ++i) {
				to[i] = from[i];
			}
			script += 3 + (script[2] + 3) / 4;
		}

		u16 keys = ~REG16(0x04000130) & 0x3FF;
		if ((keys & 1) && !saved) {
			flash_write(0, 0x42);
			saved = 1;
		}

		/* One tile row per frame: a block for each button, lit while it is held */
		u32 row = frame % 160;
		volatile u16* line = (volatile u16*) 0x06000000 + row * 240;
		for (u32 x = 0; x < 240; ++x) {
			u32 button = x / 24;
			line[x] = (keys >> button) & 1 ? 0x7FFF : (u16) ((button * 3) | (row / 6) << 5 | 12 << 10);
		}
		++frame;
	}
}
