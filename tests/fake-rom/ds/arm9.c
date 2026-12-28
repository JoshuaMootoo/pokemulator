/* A small DS program for testing the emulator. It paints coloured bars, with the last one white while A is held,
 * reports what it sees at STATUS, and writes 0x42 to the start of its save memory the first time A is pressed. */
typedef unsigned char u8;
typedef unsigned short u16;
typedef unsigned int u32;
#define R16(a) (*(volatile u16*) (a))
#define R32(a) (*(volatile u32*) (a))
#define STATUS ((volatile u32*) 0x02300000) /* Frames, keys, saved. The other processor puts the pen after these. */

__attribute__((section(".start"), naked)) void _start(void) {
	__asm__("mov r0, #0x04000000\n str r0, [r0, #0x208]\n ldr sp, =0x02380000\n b main");
}

static void spi(u8 value) {
	R16(0x040001A2) = value;
	while (R16(0x040001A0) & 0x80) { }
}

static void write_save(u8 value) {
	const u16 last = 0xA000, more = 0xA040;
	R16(0x040001A0) = last;
	spi(0x06); /* Allow writing. */
	R16(0x040001A0) = more;
	spi(0x0A); /* Write a page, at address 0. */
	spi(0);
	spi(0);
	spi(0);
	R16(0x040001A0) = last;
	spi(value);
}

void main(void) {
	R16(0x04000304) = 0x8003;     /* Screens on, this one at the top. */
	R16(0x04000240) = 0x80;       /* Video memory bank A holds the picture, */
	R32(0x04000000) = 0x00020000; /* which is shown as it is. */
	STATUS[0] = STATUS[1] = STATUS[2] = 0;
	for (;;) {
		while (R16(0x04000006) == 192) { }
		while (R16(0x04000006) != 192) { }
		u32 keys = ~R16(0x04000130) & 0x3FF;
		STATUS[0]++;
		STATUS[1] = keys;
		for (int i = 0; i < 256 * 192; i++) {
			static const u16 bars[] = { 0x001F, 0x03E0, 0x7C00 };
			int bar = i % 256 / 64;
			((volatile u16*) 0x06800000)[i] = bar < 3 ? bars[bar] : keys & 1 ? 0x7FFF : 0;
		}
		if ((keys & 1) && !STATUS[2]) {
			STATUS[2] = 1;
			write_save(0x42);
		}
	}
}
