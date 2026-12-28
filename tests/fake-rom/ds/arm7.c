/* The DS's second processor: plays a steady tone, and passes on X, Y and whether the pen is down. */
typedef unsigned short u16;
typedef unsigned int u32;
#define R16(a) (*(volatile u16*) (a))
#define R32(a) (*(volatile u32*) (a))

__attribute__((section(".start"), naked)) void _start(void) {
	__asm__("mov r0, #0x04000000\n str r0, [r0, #0x208]\n ldr sp, =0x0380F000\n b main");
}

void main(void) {
	R16(0x04000304) = 1;
	R16(0x04000500) = 0x807F;
	R16(0x04000504) = 0x200;
	R16(0x04000488) = (u16) -(16756991 / (440 * 8));
	R32(0x04000480) = 0xE340007F; /* A square wave on channel 8. */
	for (;;) {
		R32(0x02300010) = ~R16(0x04000136) & 0x43; /* X, Y, and the pen at 0x40. */
	}
}
