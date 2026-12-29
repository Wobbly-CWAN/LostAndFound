using System;
using System.IO;
using System.Linq;
using LostAndFound;

// The pure logic. The tests of FloatMath, Clock, DryTrail and ShorePlan go here too.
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
Check("items.txt has more than 20 ids", items.Count > 20);
Check("items-exclude.txt has ids", excluded.Count > 0);
Check("the two lists don't overlap", !items.Overlaps(excluded));
Check("no id is in items.txt twice",
    File_("items.txt").Split('\n').Count(l => l.Trim().Length > 0 && !l.StartsWith("#")) == items.Count);

Console.WriteLine(failed == 0 ? $"all {passed} tests passed" : $"{failed} failed, {passed} passed");
return failed == 0 ? 0 : 1;
