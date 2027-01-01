// stdlib/libc/string/memcpy.cs

using System;
using System.Runtime.InteropServices;

static unsafe partial class std
{
    public static void* memcpy(void* dest, void* src, size_t count)
    {
        NativeMemory.Copy(src, dest, (nuint)count);
        return dest;
    }
}
