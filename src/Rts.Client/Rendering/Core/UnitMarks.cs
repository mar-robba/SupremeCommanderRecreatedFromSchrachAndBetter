using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Rts.Client.UI;
using Rts.Gpu;
using Rts.Platform;
using Rts.Sim.Data;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Rendering;

/// <summary>How the marks of a blueprint look (marks.glsl): its cell in the sheet, the selected one to the right of it; its sizes on the map.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct MarkLook { public uint Cell, Side; public float Footprint; public uint Kind; public float Radius, Middle; }

/// <summary>Something seen that is no unit of the snapshot: a last-seen structure, a radar contact.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct MarkContact { public Vector3 Position; public uint ModelAndArmy; public Vector2 Velocity; public float Phase; public uint Flags; }

/// <summary>
/// (R6) What stands for a unit on the flat screen, on Vulkan: strategic icons and the health ticks under them, bars near the camera (UnitMarks.Bars.cs), dots of the minimap and
/// radar contacts (UnitMarks.Dots.cs), dots of wrecks (UnitMarks.Wrecks.cs). One instance a unit, which the card reads
/// from the poses of <see cref="UnitTable"/>: the processor sends a list of slots once a tick, and which are selected when that changes.
/// <list type="bullet">
/// <item><see cref="Update"/> once a frame, before the interface is recorded; then <see cref="Add"/> at the place in the order of <see cref="Draw2D"/>.</item>
/// <item>The list: last-seen structures, then <see cref="UnitList.IconStructures"/> to <see cref="UnitList.IconCommand"/>, each in slot order. One draw keeps
/// the order of its instances, so what overlaps does not flicker. Only units of the current snapshot are in it.</item>
/// <item>The icons are drawn for the pixels they cover (<see cref="IconAtlas.RasterCell"/> at the blueprint's side), not made smaller from a large picture.</item>
/// </list>
/// </summary>
public sealed unsafe partial class UnitMarks : IDrawInInterface, IDisposable
{
    public enum Marks { Icons, Ticks, Bars, Dots, Blips, BlipDots, Wrecks }

    [StructLayout(LayoutKind.Sequential)]
    public struct MarksParameters
    {
        public ulong View, Before, Now, Contacts, Entries, Looks, Colors, Selected;
        public Vector2 Size;
        public float Scale, Shown;
        public Vector4 Form;
        public uint Sheet, Nearest;
        public float Thick, Dot;
        public uint What, Count;
        public float Time;
        public uint Teams;
    }

    /// <summary>In an entry of the list: a row of the contacts and no slot; under construction.</summary>
    public const uint Contact = 0x80000000, Building = 0x40000000;
    const int MaxArmies = 32, Colors = MaxArmies + 9, SheetWidth = 512;

    readonly GpuDevice _device;
    readonly PipelineHandle _pipeline;
    readonly BufferHandle _view, _looks, _colorsOnCard;
    readonly UnitTable _poses;
    readonly BlueprintDb _db;
    readonly SamplerHandle _nearest;
    readonly Vector4[] _colors = new Vector4[Colors], _newColors = new Vector4[Colors];
    TextureHandle _sheet;
    float _scale;
    uint[] _entries = [];
    MarkContact[] _contacts = [];
    ulong[] _selected = new ulong[1];
    BufferHandle _entriesOnCard, _contactsOnCard, _selectedOnCard;
    int _entryRoom, _contactRoom, _selectedRoom, _count, _ghosts, _writes = -1, _selections;

    public static PipelineHandle Pipeline(GpuDevice device) => device.CreatePipeline(new GpuPipeline("marks")
        { Vertex = VulkanFrame.Shader("marks.vert"), Fragment = VulkanFrame.Shader("marks.frag"), Color = VulkanFrame.TargetFormat, Blend = GpuBlend.ByAlpha });

    /// <param name="view">A buffer that starts with the frame's <see cref="ShaderData.View"/>.</param>
    /// <param name="poses">Borrowed, and brought to the tick by <see cref="Update"/>.</param>
    public UnitMarks(GpuDevice device, PipelineHandle pipeline, BufferHandle view, UnitTable poses, BlueprintDb db)
    {
        (_device, _pipeline, _view, _poses, _db) = (device, pipeline, view, poses, db);
        _looks = device.CreateBuffer("marks", "looks", Math.Max(1, db.Count) * sizeof(MarkLook));
        _colorsOnCard = device.CreateBuffer("marks", "colors", Colors * sizeof(Vector4));
        _nearest = device.CreateSampler("marks", linear: false, repeat: false);
    }

    /// <summary>Entries of the last tick, ghosts first.</summary>
    public ReadOnlySpan<uint> Entries => _entries.AsSpan(0, _count);
    public long BytesSent { get; private set; }

    /// <summary>Sends what is new: a tick's list and poses, the selection, colors, the sheet when a pixel of the window becomes another number of the card's.</summary>
    /// <param name="scale">Pixels of the card in one of the window.</param>
    public void Update(PoseTable poses, SimSnapshot cur, SlotSet selected, ReadOnlySpan<Colour> armies, float scale)
    {
        _poses.Update(poses);
        if (scale != _scale) MakeSheet(scale);
        Array.Fill(_newColors, new Vector4(0.7f, 0.7f, 0.7f, 0));
        for (int i = 0; i < Math.Min(armies.Length, MaxArmies); i++)
            _newColors[i] = Of(armies[i]) with { W = (float)TeamPalette.MarkOf(i, i < cur.Armies.Length ? cur.Armies[i].Team : 0) };
        for (int i = 0; i < Shades.Length; i++) _newColors[MaxArmies + i] = Of(Shades[i]);
        if (!_newColors.AsSpan().SequenceEqual(_colors))
        {
            _newColors.CopyTo(_colors, 0);
            Send<Vector4>(_colorsOnCard, _colors);
        }
        SendSelection(selected, poses.Now.Length);
        if (poses.Writes == _writes) return;
        _writes = poses.Writes;
        List(poses.Lists, cur);
    }

    static Vector4 Of(Colour c) => new Vector4(c.R, c.G, c.B, 0) / 255;

    void List(UnitLists lists, SimSnapshot cur)
    {
        int ghosts = _ghosts = cur.GhostCount, contacts = ghosts + (_blips = cur.BlipCount);
        if (_entries.Length < ghosts + cur.UnitCount) _entries = new uint[Math.Max(4096, (int)BitOperations.RoundUpToPowerOf2((uint)(ghosts + cur.UnitCount)))];
        if (_contacts.Length < contacts) _contacts = new MarkContact[Math.Max(256, (int)BitOperations.RoundUpToPowerOf2((uint)contacts))];
        _count = 0;
        for (int i = 0; i < ghosts; i++)
        {
            ref var g = ref cur.Ghosts[i];
            _contacts[i] = new MarkContact { Position = g.Pos, ModelAndArmy = (uint)g.Bp & 0xFFFF | (uint)g.Army << 16 };
            _entries[_count++] = Contact | (uint)i;
        }
        ListBlips(cur);
        for (var layer = UnitList.IconStructures; layer <= UnitList.IconCommand; layer++)
            foreach (int slot in lists[layer])
                _entries[_count++] = (uint)slot | ((cur.At(slot).Flags & UnitFlags.UnderConstruction) != 0 ? Building : 0);
        Room(ref _entriesOnCard, ref _entryRoom, _entries.Length, sizeof(uint), "list");
        Room(ref _contactsOnCard, ref _contactRoom, Math.Max(1, _contacts.Length), sizeof(MarkContact), "contacts");
        if (_count > 0) Send<uint>(_entriesOnCard, _entries.AsSpan(0, _count));
        if (contacts > 0) Send<MarkContact>(_contactsOnCard, _contacts.AsSpan(0, contacts));
    }

    void SendSelection(SlotSet selected, int slots)
    {
        int words = Math.Max(1, (slots + 63) / 64);
        bool changed = _selected.Length < words || _selectedRoom == 0;
        _anySelected = false;
        if (_selected.Length < words) Array.Resize(ref _selected, words);
        Room(ref _selectedOnCard, ref _selectedRoom, _selected.Length, sizeof(ulong), "selected");
        ReadOnlySpan<ulong> bits = selected.Bits;
        for (int i = 0; i < _selected.Length; i++)
        {
            ulong now = i < bits.Length ? bits[i] : 0;
            changed |= now != _selected[i];
            _selected[i] = now;
            _anySelected |= now != 0;
        }
        if (!changed) return;
        _selections++;
        Send<ulong>(_selectedOnCard, _selected);
    }

    void Room(ref BufferHandle buffer, ref int room, int wanted, int size, string name)
    {
        if (room >= wanted) return;
        if (room > 0) _device.Destroy(buffer);
        (buffer, room) = (_device.CreateBuffer("marks", name, (long)wanted * size), wanted);
    }

    void Send<T>(BufferHandle to, ReadOnlySpan<T> rows) where T : unmanaged
    {
        _device.Upload(to, 0, rows);
        BytesSent += (long)rows.Length * sizeof(T);
    }

    /// <summary>One cell, plain and selected, for each kind, tech level and side among the blueprints, in rows.</summary>
    void MakeSheet(float scale)
    {
        if (_scale > 0) _device.Destroy(_sheet);
        _scale = scale;
        var cells = new Dictionary<(string Kind, int Tech, int Side), (int X, int Y)>();
        var looks = new MarkLook[Math.Max(1, _db.Count)];
        int x = 0, y = 0, row = 0;
        for (int i = 0; i < _db.Count; i++)
        {
            var bp = _db[i];
            var cell = (Kind: IconAtlas.Kinds[IconAtlas.KindOf(bp.Visual.Icon)], Tech: Math.Clamp(bp.Tech, 0, 3), Side: Math.Max(1, (int)MathF.Round(IconRenderer.SideOf(bp) * scale)));
            if (!cells.TryGetValue(cell, out var at))
            {
                if (x + 2 * cell.Side > SheetWidth) (x, y, row) = (0, y + row, 0);
                cells[cell] = at = (x, y);
                (x, row) = (x + 2 * cell.Side, Math.Max(row, cell.Side));
            }
            looks[i] = new MarkLook
            {
                Cell = (uint)at.X | (uint)at.Y << 16, Side = (uint)cell.Side, Footprint = MathF.Max(bp.FootprintX, bp.FootprintZ),
                Kind = (bp.IsStructure ? 1u : 0) | (bp.Has(UnitCategory.Commander) ? 2u : 0), Radius = SelectionBrackets.Radius(bp), Middle = bp.Visual.Size.Y * 0.5f,
            };
        }
        int height = Math.Max(1, y + row);
        var pixels = new byte[SheetWidth * height * 4];
        foreach (var (cell, at) in cells)
            for (int chosen = 0; chosen < 2; chosen++) IconAtlas.RasterCell(pixels, SheetWidth, cell.Side, at.X + chosen * cell.Side, at.Y, cell.Kind, cell.Tech, chosen == 1);
        _sheet = _device.CreateTexture("marks", "icons", SheetWidth, height, GpuFormat.Rgba8, GpuTextureUse.Sampled);
        _device.UploadTexture(_sheet, pixels);
        Send<MarkLook>(_looks, looks);
    }

    /// <summary>Puts them into the interface here. <paramref name="shown"/>: <see cref="IconRenderer.IconFade"/>.</summary>
    public void Add(Marks what, float shown)
    {
        if (_count == 0 || shown <= 0.001f) return;
        _shown = shown;
        ((VulkanDraw2D)Draw2D.Backend).Insert(this, (int)what);
    }
    float _shown;

    /// <summary>Who sees only last-seen structures and radar contacts since the start of the game has no poses.</summary>
    bool AnyPoses => _poses.Now != default;

    public void Declare(GpuPass pass)
    {
        pass.Reads(_view).Reads(_looks).Reads(_colorsOnCard).Reads(_selectedOnCard);
        if (AnyPoses) pass.Reads(_poses.Before).Reads(_poses.Now);
        if (_count > 0) pass.Reads(_entriesOnCard);
        if (_bars > 0) pass.Reads(_barsOnCard);
        if (_ghosts + _blips > 0) pass.Reads(_contactsOnCard);
        if (_wrecks > 0) pass.Reads(_wrecksOnCard);
    }

    public void Draw(GpuCommands commands, VulkanFrame frame, int what)
    {
        commands.SetPipeline(_pipeline);
        var parameters = new MarksParameters
        {
            View = commands.AddressOf(_view), Before = AnyPoses ? commands.AddressOf(_poses.Before) : 0, Now = AnyPoses ? commands.AddressOf(_poses.Now) : 0, Contacts = _ghosts + _blips > 0 ? commands.AddressOf(_contactsOnCard) : 0,
            Entries = what == (int)Marks.Bars ? commands.AddressOf(_barsOnCard) : _count > 0 ? commands.AddressOf(_entriesOnCard) : 0, Looks = commands.AddressOf(_looks), Colors = commands.AddressOf(what == (int)Marks.Wrecks ? _wrecksOnCard : _colorsOnCard), Selected = commands.AddressOf(_selectedOnCard),
            Size = new Vector2(frame.Width, frame.Height), Scale = _scale, Shown = _shown, Sheet = _device.NumberOf(_sheet), Nearest = _device.NumberOf(_nearest),
            Thick = MathF.Round(MathF.Max(2, MathF.Round(2 * Ui.S)) * _scale), What = (uint)what, Count = (uint)_count,
            Form = what == (int)Marks.Bars ? SizesOfBars() : default,
        };
        int instances = (Marks)what switch { Marks.Icons or Marks.Ticks => _count, Marks.Bars => _bars, Marks.Wrecks => _wrecks, _ => Dots(ref parameters) };
        commands.Push(parameters);
        commands.Draw(what == (int)Marks.Ticks ? 12 : 6, instances);
    }

    public void Dispose()
    {
        _device.Destroy(_looks);
        _device.Destroy(_colorsOnCard);
        _device.Destroy(_nearest);
        if (_scale > 0) _device.Destroy(_sheet);
        if (_entryRoom > 0) _device.Destroy(_entriesOnCard);
        if (_contactRoom > 0) _device.Destroy(_contactsOnCard);
        if (_selectedRoom > 0) _device.Destroy(_selectedOnCard);
        if (_barRoom > 0) _device.Destroy(_barsOnCard);
        if (_wreckRoom > 0) _device.Destroy(_wrecksOnCard);
    }
}
