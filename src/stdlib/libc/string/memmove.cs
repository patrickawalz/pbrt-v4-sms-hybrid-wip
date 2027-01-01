// stdlib/libc/string/memmove.cs

using System;
using System.Runtime.InteropServices;

static unsafe partial class std
{
    public static void* memmove(void* dest, void* src, size_t count)
    {
        // (NativeMemory.Copy is the memmove of the platform: the blocks may overlap)
        NativeMemory.Copy(src, dest, (nuint)count);
        return dest;
    }
}
