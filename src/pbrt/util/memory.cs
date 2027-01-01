// pbrt is Copyright(c) 1998-2020 Matt Pharr, Wenzel Jakob, and Greg Humphreys.
// The pbrt source code is licensed under the Apache License, Version 2.0.
// SPDX: Apache-2.0
// util/memory.h, util/memory.cpp
//
// (not as in pbrt-v4) C++ polymorphic allocators and arena allocation have no counterpart under a garbage collector: there is no Allocator and no
// ScratchBuffer, no method takes one, and objects are ordinary managed allocations.

using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace pbrt
{
    public static partial class pbrt
    {
        public static size_t GetCurrentRSS()
        {
            return (size_t)Process.GetCurrentProcess().WorkingSet64;
        }

        public static unsafe void* AllocAligned(size_t size)
        {
            return NativeMemory.AlignedAlloc((nuint)size, PBRT_L1_CACHE_LINE_SIZE);
        }

        public static unsafe T* AllocAligned<T>(size_t count)
            where T : unmanaged
        {
            return (T*)AllocAligned(count * (size_t)sizeof(T));
        }

        public static unsafe void FreeAligned(void* ptr)
        {
            NativeMemory.AlignedFree(ptr);
        }
    }


    // TrackedMemoryResource: tracks allocation totals reported by callers.
    public class TrackedMemoryResource
    {
        public size_t CurrentAllocatedBytes()
        {
            return (size_t)Interlocked.Read(ref allocatedBytes);
        }

        public size_t MaxAllocatedBytes()
        {
            return (size_t)Interlocked.Read(ref maxAllocatedBytes);
        }

        private long allocatedBytes, maxAllocatedBytes;
    }

}  // namespace pbrt
