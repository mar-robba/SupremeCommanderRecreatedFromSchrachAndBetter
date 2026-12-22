using System.Numerics;
using Rts.Sim.Combat;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.World;

namespace Rts.Sim.Tests;

/// <summary>(owner session 2026-12-16) Unit hitboxes (combat.md "Hitboxes", Combat/Hitbox): boxes from the drawn
/// models, turned with the hull, hit by shots, shells, torpedoes.</summary>
public class HitboxTests
{
    private static readonly float[] Headings = [0f, 0.7f, MathF.PI / 2, 2.5f, MathF.PI, -1.2f];

    [Fact]
    public void FrameMatchesTheDrawnModelAndRoundTrips()
    {
        // The renderer (UnitRenderer.AddUnit) draws model +Z along (cos h, sin h) and model +X = up × forward = (sin h, −cos h).
        var pos = new Vector2(30, 40);
        foreach (float h in Headings)
        {
            var (c, s) = Hitbox.Heading(h);
            var fwd = Hitbox.ToWorld(new Vector3(0, 0, 1), pos, 5f, c, s);
            var right = Hitbox.ToWorld(new Vector3(1, 0, 0), pos, 5f, c, s);
            Near(new Vector3(pos.X + MathF.Cos(h), 5f, pos.Y + MathF.Sin(h)), fwd);
            Near(new Vector3(pos.X + MathF.Sin(h), 5f, pos.Y - MathF.Cos(h)), right);
            var m = new Vector3(0.7f, 1.3f, -2.1f);
            Near(m, Hitbox.ToLocal(Hitbox.ToWorld(m, pos, 5f, c, s), pos, 5f, c, s));
        }
    }

    [Fact]
    public void SegmentEntersTheBoxTurnedWithTheHeading()
    {
        // A box 2 wide (model X), 1 high, 6 long (model Z), at the origin.
        HitBox[] boxes = [new HitBox(new Vector3(-1, 0, -3), new Vector3(1, 1, 3))];
        var a = new Vector3(2, 0.5f, 10);
        var b = new Vector3(2, 0.5f, -10); // along world −z, 2 to the side in world x
        var (c0, s0) = Hitbox.Heading(0f); // forward = +x: the box spans x in [−3, 3]
        float t = Hitbox.Segment(boxes, Vector2.Zero, 0f, c0, s0, a, b);
        Assert.InRange(t, 0.4f, 0.46f); // enters at world z = +1 (the box's side), t = 9 / 20
        var (c1, s1) = Hitbox.Heading(MathF.PI / 2); // forward = +z: x in [−1, 1]
        Assert.Equal(-1f, Hitbox.Segment(boxes, Vector2.Zero, 0f, c1, s1, a, b));
        // Above the box: a miss; starting inside: 0.
        Assert.Equal(-1f, Hitbox.Segment(boxes, Vector2.Zero, 0f, c0, s0, a + new Vector3(0, 1.2f, 0), b + new Vector3(0, 1.2f, 0)));
        Assert.Equal(0f, Hitbox.Segment(boxes, Vector2.Zero, 0f, c0, s0, new Vector3(0, 0.5f, 0), b));
        // Footprints (torpedoes) ignore the height.
        Assert.InRange(Hitbox.Segment2D(boxes, Vector2.Zero, c0, s0, new Vector2(2, 10), new Vector2(2, -10)), 0.4f, 0.46f);
        Assert.Equal(-1f, Hitbox.Segment2D(boxes, Vector2.Zero, c1, s1, new Vector2(2, 10), new Vector2(2, -10)));
    }

    [Fact]
    public void ShotPastTheBowOfALongShipHitsOnlyWhenTheHullPointsThere()
    {
        // The destroyer's hull box is 9 long and 2.8 wide; the old collision sphere had radius 1.65. A shot crossing
        // 3.5 from its centre hits the bow when the ship points that way, and misses a ship turned 90°.
        Assert.True(Shoot(heading: 0f), "the bow is in the way");
        Assert.False(Shoot(heading: MathF.PI / 2), "turned, the hull is 1.4 wide");

        static bool Shoot(float heading)
        {
            var sim = NavalWorld.Basin(strip: false);
            var w = sim.World;
            var ship = NavalWorld.Spawn(sim, "uef_t2_destroyer", 1, 64, 64, heading);
            sim.Step();
            float y = w.Units.Elevation[ship.Index] + new CombatCatalog(w.Blueprints).Units[w.Units.Bp[ship.Index]].HitHeight;
            int src = w.Blueprints.IndexOf("uef_t1_frigate"); // deck gun: Land | Water
            int p = w.Projectiles.Spawn(new Vector3(67.5f, y, 80), new Vector3(0, 0, -25f), 0, UnitHandle.None, src, 0,
                UnitHandle.None, new Vector3(67.5f, y, 40), 30f, 0f, 2f, 0f);
            Assert.True(p >= 0);
            float before = w.Units.Health[ship.Index];
            TestUtil.Run(sim, 15);
            return w.Units.Health[ship.Index] < before;
        }
    }

    [Fact]
    public void ShellStopsOnAnEnemyInFrontOfItsTarget()
    {
        // Before: a shell only hit its own target. Now it stops on the first enemy box in its path.
        var sim = CombatWorld.Flat();
        var w = sim.World;
        var blocker = CombatWorld.Spawn(sim, "uef_t1_engineer", 1, 60, 64);
        var target = CombatWorld.Spawn(sim, "uef_t1_engineer", 1, 70, 64);
        sim.Step();
        float y = w.Units.Elevation[blocker.Index] + 0.25f;
        int src = w.Blueprints.IndexOf("uef_t1_artillery");
        int p = w.Projectiles.Spawn(new Vector3(56, y, 64), new Vector3(20f, 0, 0), 0, UnitHandle.None, src, 0,
            target, new Vector3(70, y, 64), 40f, 0f, 3f, 0.5f);
        w.Projectiles.Flags[p] = ProjectileFlags.Ballistic;
        float hb = w.Units.Health[blocker.Index], ht = w.Units.Health[target.Index];
        TestUtil.Run(sim, 15);
        Assert.False(w.Projectiles.Alive[p]);
        Assert.True(w.Units.Health[blocker.Index] < hb, "the shell hits the engineer in front");
        Assert.Equal(ht, w.Units.Health[target.Index]);
    }

    [Fact]
    public void GroundHitOfASingleTargetShotDamagesNobody()
    {
        // The engineer's box is 0.81 wide; a shot landing 0.8 beside it used to damage it (radius + 0.5), as in FA it does not.
        var sim = CombatWorld.Flat();
        var w = sim.World;
        var eng = CombatWorld.Spawn(sim, "uef_t1_engineer", 1, 64, 64); // heading 0: model X = world −z
        sim.Step();
        float g = w.Units.Elevation[eng.Index];
        int src = w.Blueprints.IndexOf("uef_t1_tank");
        int p = w.Projectiles.Spawn(new Vector3(64, g + 3, 64.8f), new Vector3(0, -20f, 0), 0, UnitHandle.None, src, 0,
            eng, new Vector3(64, g, 64.8f), 40f, 0f, 2f, 0f);
        float before = w.Units.Health[eng.Index];
        TestUtil.Run(sim, 10);
        Assert.False(w.Projectiles.Alive[p]);
        Assert.Equal(before, w.Units.Health[eng.Index]);
    }

    [Fact]
    public void TorpedoHitsTheHullFootprint()
    {
        // The frigate's hull box is 6 long and 2 wide (the old circle: radius 1.25; a frigate has no anti-torpedo
        // defense that could shoot the torpedo down).
        Assert.True(Run(heading: 0f), "a torpedo 2.5 beside the centre meets the bow");
        Assert.False(Run(heading: MathF.PI / 2), "and passes a ship turned 90°");

        static bool Run(float heading)
        {
            var sim = NavalWorld.Basin(strip: false);
            var w = sim.World;
            var ship = NavalWorld.Spawn(sim, "uef_t1_frigate", 1, 64, 64, heading);
            sim.Step();
            int src = w.Blueprints.IndexOf("uef_t1_sub");
            float y = NavalWorld.Water - Naval.Torpedoes.RunDepth;
            int p = w.Projectiles.Spawn(new Vector3(66.5f, y, 80), new Vector3(0, 0, -8f), 0, UnitHandle.None, src, 0,
                UnitHandle.None, new Vector3(66.5f, y, 40), 30f, 0f, 6f, 0f);
            w.Projectiles.Flags[p] = ProjectileFlags.Torpedo;
            float before = w.Units.Health[ship.Index];
            TestUtil.Run(sim, 40);
            return w.Units.Health[ship.Index] < before;
        }
    }

    [Fact]
    public void EveryAimPointLiesInsideOneOfTheUnitsBoxes()
    {
        // Weapons aim at (position, Elevation + HitHeight): it must be inside a box, else an exact shot could miss.
        var cat = new CombatCatalog(TestUtil.Db);
        var bad = new List<string>();
        for (int b = 0; b < TestUtil.Db.Count; b++)
        {
            var info = cat.Units[b];
            var aim = new Vector3(0, info.HitHeight, 0);
            bool inside = false;
            foreach (var box in info.Boxes)
                inside |= aim.X >= box.Min.X && aim.X <= box.Max.X && aim.Y >= box.Min.Y && aim.Y <= box.Max.Y && aim.Z >= box.Min.Z && aim.Z <= box.Max.Z;
            if (!inside) bad.Add(TestUtil.Db[b].Id);
        }
        Assert.True(bad.Count == 0, "aim point outside every box: " + string.Join(", ", bad));
    }

    [Fact]
    public void EveryUnitHasBoxesFromTheFileAndVariantsKeepTheirBase()
    {
        var db = TestUtil.Db;
        var missing = db.All.Where(b => b.EnhancementBase < 0 && b.Hitboxes.Length == 0).Select(b => b.Id).ToList();
        Assert.True(missing.Count == 0, "no hitboxes (run --export-hitboxes): " + string.Join(", ", missing));
        int variants = 0;
        foreach (var v in db.All.Where(b => b.EnhancementBase >= 0))
        {
            var bas = db[v.EnhancementBase];
            Assert.Equal(bas.Hitboxes.Length, v.Hitboxes.Length);
            for (int i = 0; i < v.Hitboxes.Length; i++)
            {
                Assert.Equal(bas.Hitboxes[i].Size, v.Hitboxes[i].Size);
                Assert.Equal(bas.Hitboxes[i].Offset, v.Hitboxes[i].Offset);
            }
            variants++;
        }
        Assert.True(variants > 0);
    }

    [Fact]
    public void HitboxFileRoundTripsAndRejectsBadBoxes()
    {
        var src = new Dictionary<string, HitboxBlueprint[]>
        {
            ["b_unit"] = [new() { Size = new Vector3(1.25f, 0.5f, 2), Offset = new Vector3(0, 0.25f, -0.1f) }],
            ["a_unit"] =
            [
                new() { Size = new Vector3(3, 1, 9), Offset = new Vector3(0, 0.5f, 0) },
                new() { Size = new Vector3(1, 0.75f, 2), Offset = new Vector3(-0.004f, 1.38f, 0.5f) },
            ],
        };
        string text = HitboxFile.Write(src);
        Assert.True(text.IndexOf("a_unit", StringComparison.Ordinal) < text.IndexOf("b_unit", StringComparison.Ordinal), "ids in order");
        Assert.DoesNotContain("-0,", text);
        var back = HitboxFile.Parse(text);
        Assert.Equal(2, back.Count);
        Assert.Equal(2, back["A_UNIT"].Length); // ids ignore case
        Assert.Equal(new Vector3(1, 0.75f, 2), back["a_unit"][1].Size);
        Assert.Equal(new Vector3(0, 1.38f, 0.5f), back["a_unit"][1].Offset);
        Assert.Equal(text, HitboxFile.Write(back));

        Assert.Throws<InvalidDataException>(() => HitboxFile.Parse("{\"Units\": {\"x\": [[1, 2, 3]]}}"));
        Assert.Throws<InvalidDataException>(() => HitboxFile.Parse("{\"Units\": {\"x\": [[1, 0, 3, 0, 0, 0]]}}"));
        Assert.Throws<InvalidDataException>(() => HitboxFile.Parse("{\"Version\": 99, \"Units\": {}}"));

        // A blueprint with its own boxes keeps them; without, it gets the file's.
        var own = new UnitBlueprint { Id = "a_unit", Hitboxes = [new() { Size = Vector3.One }] };
        var plain = new UnitBlueprint { Id = "b_unit" };
        var other = new UnitBlueprint { Id = "c_unit" };
        var db = new BlueprintDb();
        db.Add(own);
        db.Add(plain);
        db.Add(other);
        HitboxFile.Apply(db, back);
        Assert.Single(own.Hitboxes);
        Assert.Equal(Vector3.One, own.Hitboxes[0].Size);
        Assert.Equal(new Vector3(1.25f, 0.5f, 2), plain.Hitboxes[0].Size);
        Assert.NotSame(back["b_unit"][0], plain.Hitboxes[0]); // a copy: blueprints never share box objects
        Assert.Empty(other.Hitboxes);
    }

    [Fact]
    public void WithoutBoxesAUnitIsItsVisualSize()
    {
        var bp = new UnitBlueprint { Id = "x" };
        bp.Visual.Size = new Vector3(2, 1, 4);
        var boxes = Hitbox.Compile(bp);
        Assert.Single(boxes);
        Assert.Equal(new Vector3(-1, 0, -2), boxes[0].Min);
        Assert.Equal(new Vector3(1, 1, 2), boxes[0].Max);
        Assert.Equal(MathF.Sqrt(5), Hitbox.Reach(boxes), 4);
    }

    private static void Near(Vector3 expected, Vector3 actual)
    {
        Assert.True(Vector3.Distance(expected, actual) < 1e-4f, $"expected {expected}, got {actual}");
    }
}
