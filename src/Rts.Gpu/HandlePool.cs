// The idea (index + generation, the pool's tag in the generation's top byte) is adapted from s&box,
// engine/Borealis.Vulkan/HandlePool.cs. Copyright (c) 2025 Facepunch Studios Ltd, MIT licence:
// Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated
// documentation files (the "Software"), to deal in the Software without restriction, including without limitation the
// rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit
// persons to whom the Software is furnished to do so, subject to the following conditions: the above copyright notice
// and this permission notice shall be included in all copies or substantial portions of the Software. THE SOFTWARE IS
// PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF
// MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT
// HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE,
// ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
namespace Rts.Gpu;

/// <summary>
/// Records named by an index and a generation. Removing a record changes its generation, so an old handle is noticed.
/// The top byte of a generation is the pool's own tag: a handle of another device names nothing here. Main thread only.
/// </summary>
internal sealed class HandlePool<T>(string kind) where T : class
{
    const int TagShift = 24;
    const uint CountMask = (1u << TagShift) - 1;
    static int s_lastTag;

    readonly uint _tag = (uint)(Interlocked.Increment(ref s_lastTag) % 255 + 1) << TagShift;
    readonly List<(T? Record, uint Generation)> _slots = [(null, 0)];
    readonly Stack<uint> _free = new();

    public int Count => _slots.Count - 1 - _free.Count;

    public (uint Index, uint Generation) Add(T record)
    {
        if (!_free.TryPop(out uint index))
        {
            index = (uint)_slots.Count;
            _slots.Add((null, _tag | 1));
        }
        uint generation = _slots[(int)index].Generation;
        _slots[(int)index] = (record, generation);
        return (index, generation);
    }

    /// <summary>The record, or an exception that says what is wrong with the handle.</summary>
    public T Get(uint index, uint generation)
    {
        if (generation != 0 && index < _slots.Count && _slots[(int)index] is { Record: { } record } slot && slot.Generation == generation) return record;
        throw new GpuException(generation == 0 ? $"no {kind}: an empty handle"
            : (generation & ~CountMask) != _tag ? $"{kind} {index} belongs to another device"
            : $"{kind} {index} was used after its end");
    }

    public T Remove(uint index, uint generation)
    {
        T record = Get(index, generation);
        uint count = (generation + 1) & CountMask;
        _slots[(int)index] = (null, _tag | (count == 0 ? 1 : count));
        _free.Push(index);
        return record;
    }

    /// <summary>Another record under the same handle.</summary>
    public void Replace(T old, T record)
    {
        int index = _slots.FindIndex(s => s.Record == old);
        _slots[index] = (record, _slots[index].Generation);
    }

    public IEnumerable<T> Live => _slots.Where(s => s.Record != null).Select(s => s.Record!);
}
