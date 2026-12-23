using System.Diagnostics;
using System.Runtime.InteropServices;
using Raylib_cs;

namespace Rts.Client.Rendering;

/// <summary>
/// (R1) CPU time spent inside the OpenGL driver, apart from ours. raylib's library exports the table of driver functions
/// (<c>glad_gl...</c>, writable data) and everything in the client calls through it, raylib's hidden batch flushes and our
/// own raw loads (<see cref="GpuTimer"/>, PostFx, ...) alike. <see cref="Install"/> puts a timing wrapper in the slots of the
/// calls that upload, draw, clear, copy or read, and must run right after the window opens, before anybody keeps a pointer.
/// Only --perf-log and screenshot runs install it: the normal game calls the driver's own functions.
/// NOT counted: state calls (programs, uniforms, binds, blend; the wrapper would cost more than they do), queries, shader
/// compiling. When Mesa runs the calls on its own thread these times are only the queueing: <see cref="DriverThreads"/>.
/// </summary>
public static unsafe class DriverTimer
{
    private const int Upload = 0, Draw = 1, Other = 2;
    private static readonly long[] _ticks = new long[3], _calls = new long[3];
    public static bool Installed { get; private set; }

    /// <summary>Stopwatch ticks inside the driver since the start.</summary>
    public static long Ticks => _ticks[0] + _ticks[1] + _ticks[2];

    public static (long Upload, long Draw, long Other, long Calls) Totals => (_ticks[0], _ticks[1], _ticks[2], _calls[0] + _calls[1] + _calls[2]);

    private static delegate* unmanaged<uint, nint, void*, uint, void> _BufferData;
    private static delegate* unmanaged<uint, nint, nint, void*, void> _BufferSubData;
    private static delegate* unmanaged<uint, int, int, int, int, int, uint, uint, void*, void> _TexImage2D;
    private static delegate* unmanaged<uint, int, int, int, int, int, uint, uint, void*, void> _TexSubImage2D;
    private static delegate* unmanaged<uint, int, int, int, int, int, int, uint, uint, void*, void> _TexImage3D;
    private static delegate* unmanaged<uint, int, int, int, int, int, int, int, uint, uint, void*, void> _TexSubImage3D;
    private static delegate* unmanaged<uint, int, int, void> _DrawArrays;
    private static delegate* unmanaged<uint, int, uint, void*, void> _DrawElements;
    private static delegate* unmanaged<uint, int, int, int, void> _DrawArraysInstanced;
    private static delegate* unmanaged<uint, int, uint, void*, int, void> _DrawElementsInstanced;
    private static delegate* unmanaged<uint, void> _Clear;
    private static delegate* unmanaged<int, int, int, int, int, int, int, int, uint, uint, void> _BlitFramebuffer;
    private static delegate* unmanaged<uint, int, int, int, int, int, int, int, void> _CopyTexSubImage2D;
    private static delegate* unmanaged<uint, void> _GenerateMipmap;
    private static delegate* unmanaged<int, int, int, int, uint, uint, void*, void> _ReadPixels;
    private static delegate* unmanaged<void> _Flush;
    private static delegate* unmanaged<void> _Finish;
    private static delegate* unmanaged<int, uint*, void> _GenTextures;
    private static delegate* unmanaged<int, uint*, void> _GenBuffers;
    private static delegate* unmanaged<int, uint*, void> _GenRenderbuffers;
    private static delegate* unmanaged<uint, uint, uint, uint, int, void> _FramebufferTexture2D;

    public static void Install()
    {
        if (Installed || !NativeLibrary.TryLoad("raylib", typeof(Raylib).Assembly, null, out var lib)) return;
        _BufferData = (delegate* unmanaged<uint, nint, void*, uint, void>)Replace(lib, "glBufferData", (nint)(delegate* unmanaged<uint, nint, void*, uint, void>)&BufferData);
        _BufferSubData = (delegate* unmanaged<uint, nint, nint, void*, void>)Replace(lib, "glBufferSubData", (nint)(delegate* unmanaged<uint, nint, nint, void*, void>)&BufferSubData);
        _TexImage2D = (delegate* unmanaged<uint, int, int, int, int, int, uint, uint, void*, void>)Replace(lib, "glTexImage2D", (nint)(delegate* unmanaged<uint, int, int, int, int, int, uint, uint, void*, void>)&TexImage2D);
        _TexSubImage2D = (delegate* unmanaged<uint, int, int, int, int, int, uint, uint, void*, void>)Replace(lib, "glTexSubImage2D", (nint)(delegate* unmanaged<uint, int, int, int, int, int, uint, uint, void*, void>)&TexSubImage2D);
        _TexImage3D = (delegate* unmanaged<uint, int, int, int, int, int, int, uint, uint, void*, void>)Replace(lib, "glTexImage3D", (nint)(delegate* unmanaged<uint, int, int, int, int, int, int, uint, uint, void*, void>)&TexImage3D);
        _TexSubImage3D = (delegate* unmanaged<uint, int, int, int, int, int, int, int, uint, uint, void*, void>)Replace(lib, "glTexSubImage3D", (nint)(delegate* unmanaged<uint, int, int, int, int, int, int, int, uint, uint, void*, void>)&TexSubImage3D);
        _DrawArrays = (delegate* unmanaged<uint, int, int, void>)Replace(lib, "glDrawArrays", (nint)(delegate* unmanaged<uint, int, int, void>)&DrawArrays);
        _DrawElements = (delegate* unmanaged<uint, int, uint, void*, void>)Replace(lib, "glDrawElements", (nint)(delegate* unmanaged<uint, int, uint, void*, void>)&DrawElements);
        _DrawArraysInstanced = (delegate* unmanaged<uint, int, int, int, void>)Replace(lib, "glDrawArraysInstanced", (nint)(delegate* unmanaged<uint, int, int, int, void>)&DrawArraysInstanced);
        _DrawElementsInstanced = (delegate* unmanaged<uint, int, uint, void*, int, void>)Replace(lib, "glDrawElementsInstanced", (nint)(delegate* unmanaged<uint, int, uint, void*, int, void>)&DrawElementsInstanced);
        _Clear = (delegate* unmanaged<uint, void>)Replace(lib, "glClear", (nint)(delegate* unmanaged<uint, void>)&Clear);
        _BlitFramebuffer = (delegate* unmanaged<int, int, int, int, int, int, int, int, uint, uint, void>)Replace(lib, "glBlitFramebuffer", (nint)(delegate* unmanaged<int, int, int, int, int, int, int, int, uint, uint, void>)&BlitFramebuffer);
        _CopyTexSubImage2D = (delegate* unmanaged<uint, int, int, int, int, int, int, int, void>)Replace(lib, "glCopyTexSubImage2D", (nint)(delegate* unmanaged<uint, int, int, int, int, int, int, int, void>)&CopyTexSubImage2D);
        _GenerateMipmap = (delegate* unmanaged<uint, void>)Replace(lib, "glGenerateMipmap", (nint)(delegate* unmanaged<uint, void>)&GenerateMipmap);
        _ReadPixels = (delegate* unmanaged<int, int, int, int, uint, uint, void*, void>)Replace(lib, "glReadPixels", (nint)(delegate* unmanaged<int, int, int, int, uint, uint, void*, void>)&ReadPixels);
        _Flush = (delegate* unmanaged<void>)Replace(lib, "glFlush", (nint)(delegate* unmanaged<void>)&Flush);
        _Finish = (delegate* unmanaged<void>)Replace(lib, "glFinish", (nint)(delegate* unmanaged<void>)&Finish);
        _GenTextures = (delegate* unmanaged<int, uint*, void>)Replace(lib, "glGenTextures", (nint)(delegate* unmanaged<int, uint*, void>)&GenTextures);
        _GenBuffers = (delegate* unmanaged<int, uint*, void>)Replace(lib, "glGenBuffers", (nint)(delegate* unmanaged<int, uint*, void>)&GenBuffers);
        _GenRenderbuffers = (delegate* unmanaged<int, uint*, void>)Replace(lib, "glGenRenderbuffers", (nint)(delegate* unmanaged<int, uint*, void>)&GenRenderbuffers);
        _FramebufferTexture2D = (delegate* unmanaged<uint, uint, uint, uint, int, void>)Replace(lib, "glFramebufferTexture2D", (nint)(delegate* unmanaged<uint, uint, uint, uint, int, void>)&FramebufferTexture2D);
        Installed = _DrawElements != null;
    }

    /// <summary>The driver's function of a slot, which then holds <paramref name="wrapper"/>; 0 = no such slot, nothing replaced.</summary>
    private static nint Replace(nint lib, string name, nint wrapper)
    {
        if (!NativeLibrary.TryGetExport(lib, "glad_" + name, out var slot) || *(nint*)slot == 0) return 0;
        nint real = *(nint*)slot;
        *(nint*)slot = wrapper;
        return real;
    }

    /// <summary>Calls that are not the frame's (the read of the run's picture) are not counted.</summary>
    public static bool Paused;

    private static void Add(int kind, long start) { if (Paused) return; _ticks[kind] += Stopwatch.GetTimestamp() - start; _calls[kind]++; }

    [UnmanagedCallersOnly] private static void BufferData(uint t, nint n, void* p, uint u) { long s = Stopwatch.GetTimestamp(); _BufferData(t, n, p, u); Add(Upload, s); if (p != null) GpuMemory.FilledFromCpu(n); }
    [UnmanagedCallersOnly] private static void BufferSubData(uint t, nint o, nint n, void* p) { long s = Stopwatch.GetTimestamp(); _BufferSubData(t, o, n, p); Add(Upload, s); }
    [UnmanagedCallersOnly] private static void TexImage2D(uint t, int l, int f, int w, int h, int b, uint e, uint y, void* p) { long s = Stopwatch.GetTimestamp(); _TexImage2D(t, l, f, w, h, b, e, y, p); Add(Upload, s); }
    [UnmanagedCallersOnly] private static void TexSubImage2D(uint t, int l, int x, int z, int w, int h, uint e, uint y, void* p) { long s = Stopwatch.GetTimestamp(); _TexSubImage2D(t, l, x, z, w, h, e, y, p); Add(Upload, s); }
    [UnmanagedCallersOnly] private static void TexImage3D(uint t, int l, int f, int w, int h, int d, int b, uint e, uint y, void* p) { long s = Stopwatch.GetTimestamp(); _TexImage3D(t, l, f, w, h, d, b, e, y, p); Add(Upload, s); }
    [UnmanagedCallersOnly] private static void TexSubImage3D(uint t, int l, int x, int z, int q, int w, int h, int d, uint e, uint y, void* p) { long s = Stopwatch.GetTimestamp(); _TexSubImage3D(t, l, x, z, q, w, h, d, e, y, p); Add(Upload, s); }
    [UnmanagedCallersOnly] private static void DrawArrays(uint m, int f, int n) { long s = Stopwatch.GetTimestamp(); _DrawArrays(m, f, n); Add(Draw, s); }
    [UnmanagedCallersOnly] private static void DrawElements(uint m, int n, uint y, void* p) { long s = Stopwatch.GetTimestamp(); _DrawElements(m, n, y, p); Add(Draw, s); }
    [UnmanagedCallersOnly] private static void DrawArraysInstanced(uint m, int f, int n, int i) { long s = Stopwatch.GetTimestamp(); _DrawArraysInstanced(m, f, n, i); Add(Draw, s); }
    [UnmanagedCallersOnly] private static void DrawElementsInstanced(uint m, int n, uint y, void* p, int i) { long s = Stopwatch.GetTimestamp(); _DrawElementsInstanced(m, n, y, p, i); Add(Draw, s); }
    [UnmanagedCallersOnly] private static void Clear(uint m) { long s = Stopwatch.GetTimestamp(); _Clear(m); Add(Other, s); }
    [UnmanagedCallersOnly] private static void BlitFramebuffer(int a, int b, int c, int d, int e, int f, int g, int h, uint m, uint i) { long s = Stopwatch.GetTimestamp(); _BlitFramebuffer(a, b, c, d, e, f, g, h, m, i); Add(Other, s); }
    [UnmanagedCallersOnly] private static void CopyTexSubImage2D(uint t, int l, int x, int z, int a, int b, int w, int h) { long s = Stopwatch.GetTimestamp(); _CopyTexSubImage2D(t, l, x, z, a, b, w, h); Add(Other, s); }
    [UnmanagedCallersOnly] private static void GenerateMipmap(uint t) { long s = Stopwatch.GetTimestamp(); _GenerateMipmap(t); Add(Other, s); }
    [UnmanagedCallersOnly] private static void ReadPixels(int x, int z, int w, int h, uint e, uint y, void* p) { long s = Stopwatch.GetTimestamp(); _ReadPixels(x, z, w, h, e, y, p); Add(Other, s); }
    [UnmanagedCallersOnly] private static void Flush() { long s = Stopwatch.GetTimestamp(); _Flush(); Add(Other, s); }
    [UnmanagedCallersOnly] private static void Finish() { long s = Stopwatch.GetTimestamp(); _Finish(); Add(Other, s); }
    [UnmanagedCallersOnly] private static void FramebufferTexture2D(uint t, uint a, uint x, uint id, int l) { _FramebufferTexture2D(t, a, x, id, l); GpuMemory.IsTarget(id); }
    [UnmanagedCallersOnly] private static void GenTextures(int n, uint* p) { _GenTextures(n, p); for (int i = 0; i < n; i++) GpuMemory.Created(0, p[i]); }
    [UnmanagedCallersOnly] private static void GenBuffers(int n, uint* p) { _GenBuffers(n, p); for (int i = 0; i < n; i++) GpuMemory.Created(1, p[i]); }
    [UnmanagedCallersOnly] private static void GenRenderbuffers(int n, uint* p) { _GenRenderbuffers(n, p); for (int i = 0; i < n; i++) GpuMemory.Created(2, p[i]); }
}
