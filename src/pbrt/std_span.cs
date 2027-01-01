// std_span.cs: the overloads of the std stub that take a pstd::span. They are apart from std.cs so that std.cs needs nothing
// else of pbrt, and the tools that compile by themselves (cmd/rgb2spec_opt, which the library is built from) can include it.

using System;

public static partial class std
{
    public static int partition<T>(pstd.span<T> s, Func<T, bool> pred)
    {
        return partition(s.AsSpan(), pred);
    }

    public static void nth_element<T>(pstd.span<T> s, int nth, Func<T, T, bool> comp)
    {
        nth_element(s.AsSpan(), nth, comp);
    }
}
