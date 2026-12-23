// Web builds only. Makes the garbage collector count only pointers to the START of a block as references.
//
// Unity builds its collector (Boehm) to accept a pointer anywhere inside a block. Large classes are read word by word, so their seeds,
// hashes and coordinates look like addresses, and on the web's 32-bit memory they hit big arrays nearly every time: dead arrays, and all they
// referenced, were never freed, until the page ran out of memory (PERFORMANCE.md, findings of 2026-12-22).
//
// Pointers inside a block only matter for C# running on the stack, and the web collects only when none is. So this is safe here, and ONLY
// here: never include this file in another platform.
//
// It must run before the collector starts, hence a constructor function (they run before main). Changing it later frees live memory.

extern void GC_set_all_interior_pointers(int value);
extern int GC_get_all_interior_pointers(void);

__attribute__((constructor)) static void StardustGC_Setup(void)
{
    GC_set_all_interior_pointers(0);
}

// 0 when the fix is on. C# logs it at the start (WebShell); that call also keeps this file in the build.
__attribute__((used)) int StardustGC_InteriorPointers(void)
{
    return GC_get_all_interior_pointers();
}
