using System;
using System.IO;
using System.Linq;
using LostAndFound;

// The pure logic.
int passed = 0, failed = 0;

void Check(string what, bool ok)
{
    if (ok) passed++;
    else
    {
        failed++;
        Console.WriteLine("FAIL " + what);
    }
}

string Error(string text)
{
    try { ItemRules.Parse(text); return null; }
    catch (FormatException e) { return e.Message; }
}

// FloatMath, stepped at the game's rate: speed first, then position. The surface is at 0.
const double G = 9.81, Dt = 0.02;
var still = new V3(0, 0, 0);

// Seconds until the centre stays within 0.05 m and 0.05 m/s of the surface, and the extremes on the way.
(double calm, double highest, double deepest, double reached) Sink(double half, double y, double v)
{
    double calm = -1, highest = y, deepest = -y, reached = -1;
    for (int i = 1; i <= 1000; i++)
    {
        var push = FloatMath.Step(0, y, half, new V3(0, v, 0), still, G);
        v += (push.Acceleration.Y - G) * Dt;
        y += v * Dt;
        highest = Math.Max(highest, y);
        deepest = Math.Max(deepest, -y);
        if (reached < 0 && y >= 0) reached = i * Dt;
        if (Math.Abs(y) <= 0.05 && Math.Abs(v) < 0.05) { if (calm < 0) calm = i * Dt; }
        else calm = -1;
    }
    return (calm, highest, deepest, reached);
}

foreach (var half in new[] { 0.1, 0.25, 0.5 })
{
    var deep = Sink(half, -15, 0);
    var shallow = Sink(half, -2, 0);
    var dropped = Sink(half, half, -14);
    Console.WriteLine($"float h={half}: 15 m rise {deep.highest:F3} m, surface {deep.reached:F2} s, calm {deep.calm:F2} s; " +
        $"2 m calm {shallow.calm:F2} s; 14 m/s dive {dropped.deepest:F2} m, calm {dropped.calm:F2} s");
    Check($"h {half}: from 15 m it rises at most 0.15 m above", deep.highest <= 0.15);
    Check($"h {half}: from 15 m it is calm from 12 s to 20 s", deep.calm >= 0 && deep.calm <= 12);
    Check($"h {half}: from 2 m it is calm by 4 s", shallow.calm >= 0 && shallow.calm <= 4);
    Check($"h {half}: dropped at 14 m/s it stays above 2 m deep", dropped.deepest <= 2);
    Check($"h {half}: dropped at 14 m/s it is calm by 4 s", dropped.calm >= 0 && dropped.calm <= 4);
    Check($"h {half}: at rest half under the net vertical acceleration is zero",
        Math.Abs(FloatMath.Step(0, 0, half, still, still, G).Acceleration.Y - G) < 1e-6);
    Check($"h {half}: above the surface there is no push", FloatMath.Step(0, half + 0.001, half, still, still, G).Share == 0);
    Check($"h {half}: below the depth limit there is no push", FloatMath.Step(0, -60.001, half, still, still, G).Share == 0);
}
Check("just inside the depth limit it pushes", FloatMath.Step(0, -59.9, 0.25, still, still, G).Share == 1);
double vx = 5;
for (int i = 0; i < 200; i++) vx += FloatMath.Step(0, 0, 0.25, new V3(vx, 0, 0), still, G).Acceleration.X * Dt;
Check("a 5 m/s sideways speed is under 0.1 m/s after 4 s", Math.Abs(vx) < 0.1);

// Clock: an item away from home, dry, in a loaded area, kept, with nobody about.
var dry = new Facts
{
    Managed = true, Kept = true, SquareLoaded = true, NearestPlayerToItem = double.PositiveInfinity,
    Dt = 0.5, Timeout = 300,
};
Facts With(Func<Facts, Facts> change) => change(dry);
ClockStep Rule(Func<Facts, Facts> change) => Clock.ClockRule(With(change));
Verdict Decide(Func<Facts, Facts> change) => Clock.Decide(With(change), out _);

Check("held resets", Rule(f => { f.Held = true; f.Wet = true; return f; }) == ClockStep.Reset);
Check("home resets", Rule(f => { f.Home = true; f.Wet = true; return f; }) == ClockStep.Reset);
Check("wet with a player at 5 m runs", Rule(f => { f.Wet = true; f.NearestPlayerToItem = 5; return f; }) == ClockStep.Run);
Check("wet with nobody runs", Rule(f => { f.Wet = true; return f; }) == ClockStep.Run);
Check("rescued with a player at 5 m runs", Rule(f => { f.Rescued = true; f.NearestPlayerToItem = 5; return f; }) == ClockStep.Run);
Check("an unloaded square runs", Rule(f => { f.SquareLoaded = false; return f; }) == ClockStep.Run);
Check("dry, loaded, nobody near pauses", Rule(f => f) == ClockStep.Pause);
Check("dry, loaded, a player at 5 m pauses", Rule(f => { f.NearestPlayerToItem = 5; return f; }) == ClockStep.Pause);

var unmanaged = With(f => { f.Managed = false; f.Kept = false; f.Clock = 100; return f; });
Check("not managed does nothing and has no clock",
    Clock.Decide(unmanaged, out var none) == Verdict.Nothing && none == 0);

// Ticks the facts, feeding the clock back, until something is to be done.
(Verdict verdict, int ticks, double clock) Ticks(Facts f, int most)
{
    for (int i = 1; i <= most; i++)
    {
        var verdict = Clock.Decide(f, out f.Clock);
        if (verdict != Verdict.Nothing) return (verdict, i, f.Clock);
    }
    return (Verdict.Nothing, most, f.Clock);
}

var paused = Ticks(With(f => { f.Clock = 123; return f; }), 100);
Check("a paused clock keeps its value", paused.verdict == Verdict.Nothing && paused.clock == 123);
var running = Ticks(With(f => { f.Wet = true; return f; }), 1000);
Check("a running clock reaches the timeout", running.verdict == Verdict.GoHome && running.ticks == 600);
Clock.Decide(With(f => { f.Wet = true; f.Held = true; f.Clock = 299.5; return f; }), out var grabbed);
Check("a grab resets the clock", grabbed == 0);

Check("a spawner-made copy at home is held", Decide(f => { f.Home = true; f.Kept = false; return f; }) == Verdict.Hold);
Check("a scene copy at home is not held",
    Decide(f => { f.FromScene = true; f.Home = true; f.Kept = false; return f; }) == Verdict.Nothing);
Check("a scene copy away is held", Decide(f => { f.FromScene = true; f.Kept = false; return f; }) == Verdict.Hold);
Check("a scene copy at rest at home is released",
    Decide(f => { f.FromScene = true; f.Home = true; f.HomeAtRest = true; return f; }) == Verdict.Release);
Check("a spawner-made copy at rest at home is not released",
    Decide(f => { f.Home = true; f.HomeAtRest = true; return f; }) == Verdict.Nothing);
Check("after a failed keep there is no Hold", Decide(f => { f.Kept = false; f.KeepFailed = true; return f; }) == Verdict.Nothing);

Check("a lost copy with a twin goes at once", Decide(f => { f.TwinAlive = true; f.Wet = true; return f; }) == Verdict.GoHome);
Check("a copy with a twin and a player at 5 m stays",
    Decide(f => { f.TwinAlive = true; f.Wet = true; f.NearestPlayerToItem = 5; return f; }) == Verdict.Nothing);

Facts Returning(Facts f) { f.PlayerAtOrigin = true; f.SinceAway = 60; return f; }
Check("rule 5 fires", Decide(Returning) == Verdict.GoHome);
Check("rule 5 waits a minute", Decide(f => { f = Returning(f); f.SinceAway = 59; return f; }) == Verdict.Nothing);
Check("rule 5 leaves a held item", Decide(f => { f = Returning(f); f.Held = true; return f; }) == Verdict.Nothing);
Check("rule 5 waits for a player near a dry item",
    Decide(f => { f = Returning(f); f.NearestPlayerToItem = 5; return f; }) == Verdict.Nothing);
Check("rule 5 doesn't wait for a player near a wet item",
    Decide(f => { f = Returning(f); f.NearestPlayerToItem = 5; f.Wet = true; return f; }) == Verdict.GoHome);

Check("home: a safe origin is moved to", Clock.HomeAction(false, false, false, true) == HomeStep.Move
    && Clock.HomeAction(false, true, true, true) == HomeStep.Move);
Check("home: a live twin destroys ours", Clock.HomeAction(true, false, true, true) == HomeStep.DestroyOurs);
Check("home: an unloaded origin scene destroys ours", Clock.HomeAction(false, true, false, true) == HomeStep.DestroyOurs);
Check("home: no safe origin gives up", Clock.HomeAction(false, false, false, false) == HomeStep.GiveUp);
Check("home: the twin beats the others", Clock.HomeAction(true, true, false, false) == HomeStep.DestroyOurs);

// Tuning
Check("5 minutes are 300 s", Tuning.TimeoutSeconds(5) == 300);
Tuning.TimeoutOverride = 20;
Check("the override wins", Tuning.TimeoutSeconds(5) == 20);
Tuning.TimeoutOverride = 0;
Check("0 turns the override off", Tuning.TimeoutSeconds(5) == 300);

// DryTrail: point i is at x = i, added at time i.
var origin = new P3(0, 0, 0);
var trail = new DryTrail();
Check("an empty trail has nothing", !trail.Pick(100, 2, origin, 150, out _) && trail.Newest == null);
for (int i = 1; i <= 10; i++) trail.Add(new P3(i, 0, 0), i);
Check("the newest point is the last added", trail.Newest?.X == 10);
Check("the newest point old enough is picked", trail.Pick(10, 2, origin, 150, out var old) && old.X == 8);
Check("the newest point near enough is picked", trail.Pick(100, 2, origin, 5, out var close) && close.X == 5);
Check("it wraps at 8", !trail.Pick(100, 2, origin, 2.5, out _) && trail.Pick(100, 2, origin, 3, out var first) && first.X == 3);
Check("all too new gives nothing", !trail.Pick(10, 20, origin, 150, out _));
Check("all too far gives nothing", !trail.Pick(100, 2, new P3(0, 500, 0), 150, out _));

// ShorePlan
var columns = ShorePlan.Columns().ToList();
Check("72 columns", columns.Count == 72);
Check("rings in rising order", columns.Zip(columns.Skip(1), (a, b) => b.ring >= a.ring).All(x => x));
Check("12 per ring, at the ring's radius", Enumerable.Range(0, 6).All(r => columns.Count(c => c.ring == r) == 12)
    && columns.All(c => Math.Abs(Math.Sqrt(c.dx * c.dx + c.dz * c.dz) - Tuning.Rings[c.ring]) < 1e-9));
Check("no column twice", columns.Select(c => (Math.Round(c.dx, 6), Math.Round(c.dz, 6))).Distinct().Count() == 72);

// ItemRules
const string A = "0123456789abcdef0123456789abcdef", B = "fedcba9876543210fedcba9876543210";
var parsed = ItemRules.Parse("# a comment\r\n\r\n   \n" + A + " spawn Some Prop\r\n  " + B + "  # trailing\n");
Check("comments and blank lines are skipped", parsed.SetEquals(new[] { A, B }));
Check("case and dashes are normalized",
    ItemRules.Parse("01234567-89AB-CDEF-0123-456789ABCDEF deliver X").SetEquals(new[] { A }));
Check("Normalize takes null", ItemRules.Normalize(null) == "");
Check("a short id names its line", Error("# c\n\nabc spawn X")?.StartsWith("line 3:") == true);
Check("a non-hex id is malformed", Error(new string('g', 32)) != null);
Check("an unknown kind is malformed", Error(A + " sold X") != null);
Check("a kind without a name is malformed", Error(A + " spawn") != null);

ItemRules.Load(A + " hand Key", B);
Check("Listed takes any case and dashes", ItemRules.Listed("01234567-89ab-cdef-0123-456789ABCDEF"));
Check("Listed is false for another id", !ItemRules.Listed(B));

// The shipped files
string File_(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, name));
var items = ItemRules.Parse(File_("items.txt"));
var excluded = ItemRules.Parse(File_("items-exclude.txt"));
Check("items.txt has 105 to 125 ids", items.Count >= 105 && items.Count <= 125);
Check("items-exclude.txt has 14 ids", excluded.Count == 14);
Check("the two lists don't overlap", !items.Overlaps(excluded));
Check("no id is in items.txt twice",
    File_("items.txt").Split('\n').Count(l => l.Trim().Length > 0 && !l.StartsWith("#")) == items.Count);

ItemRules.Load(File_("items.txt"), File_("items-exclude.txt"));
foreach (var (id, name) in new[]
{
    ("772bea0f121b2fe4c95ecba59f993b01", "Bobblehead_Alien"),
    ("a697dec07fa57ad4fa0a5896b0d90ce1", "Rocket_FuelCell"),
    ("3d98189a7438260468b2dcf189549aff", "FormulaWobbly_SteeringWheel"),
    ("f35cb0ce8be852441a6c295c48a42c1d", "Transporter_Obelisk_Key_1"),
    ("7b65398db8a8f0f41a481f3800d0b065", "PropShop_LargeCake"),
    ("cdad8895c75121b43bc7dd2a06fc1d3e", "GolfKey"),
})
    Check(name + " is listed", ItemRules.Listed(id));
const string Fries = "8f9cf1741639184429dce81d15c747ea", Dumpster = "4e3b8318a9112f24d84095e1a4d96ae0";
Check("PropShop_Fries is not listed", !ItemRules.Listed(Fries));
Check("dumpster_mesh is not listed", !ItemRules.Listed(Dumpster));

const string GolfKey = "cdad8895c75121b43bc7dd2a06fc1d3e";
Check("an artifact counts", ItemRules.Counts(true, false, B));
Check("a marked item counts", ItemRules.Counts(false, true, B));
Check("a listed item counts", ItemRules.Counts(false, false, GolfKey));
Check("anything else doesn't count", !ItemRules.Counts(false, false, B));
Check("an excluded item doesn't count", !ItemRules.Counts(false, false, Fries));
Check("an excluded item with the mark counts", ItemRules.Counts(false, true, Fries));

Console.WriteLine(failed == 0 ? $"all {passed} tests passed" : $"{failed} failed, {passed} passed");
return failed == 0 ? 0 : 1;
