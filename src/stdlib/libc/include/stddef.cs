// stdlib/libc/include/stddef.cs
//
// size_t and ptrdiff_t are the 64-bit integers that the port has always had them as (the target is 64 bits); with
// System.UIntPtr the arithmetic of the code that mixes them with uint64_t would need casts that the C++ does not have.

global using size_t = System.UInt64;
global using ptrdiff_t = System.Int64;
global using uintptr_t = System.UInt64;
