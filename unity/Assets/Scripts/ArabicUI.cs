using System.Collections.Generic;
using System.Text;
using UnityEngine;

// =========================================================
//  Arabic HUD support
//  Unity's IMGUI neither shapes Arabic (initial / medial / final / isolated forms)
//  nor reorders right-to-left text, so the HUD strings are converted here into
//  Arabic Presentation Forms-B laid out in visual order before they reach GUI.Label.
//  ArabicSupport-style algorithm, written for this project (MIT-compatible, no dependency).
// =========================================================
public static class Ar
{
    public static bool On = true;

    // base -> { isolated, final, initial, medial }   (0 = that form does not exist)
    static readonly Dictionary<int, int[]> Forms = new Dictionary<int, int[]>
    {
        {0x0621, new[]{0xFE80,0,0,0}},          // hamza
        {0x0622, new[]{0xFE81,0xFE82,0,0}},     // alef madda
        {0x0623, new[]{0xFE83,0xFE84,0,0}},     // alef hamza above
        {0x0624, new[]{0xFE85,0xFE86,0,0}},     // waw hamza
        {0x0625, new[]{0xFE87,0xFE88,0,0}},     // alef hamza below
        {0x0626, new[]{0xFE89,0xFE8A,0xFE8B,0xFE8C}}, // yeh hamza
        {0x0627, new[]{0xFE8D,0xFE8E,0,0}},     // alef
        {0x0628, new[]{0xFE8F,0xFE90,0xFE91,0xFE92}}, // beh
        {0x0629, new[]{0xFE93,0xFE94,0,0}},     // teh marbuta
        {0x062A, new[]{0xFE95,0xFE96,0xFE97,0xFE98}}, // teh
        {0x062B, new[]{0xFE99,0xFE9A,0xFE9B,0xFE9C}}, // theh
        {0x062C, new[]{0xFE9D,0xFE9E,0xFE9F,0xFEA0}}, // jeem
        {0x062D, new[]{0xFEA1,0xFEA2,0xFEA3,0xFEA4}}, // hah
        {0x062E, new[]{0xFEA5,0xFEA6,0xFEA7,0xFEA8}}, // khah
        {0x062F, new[]{0xFEA9,0xFEAA,0,0}},     // dal
        {0x0630, new[]{0xFEAB,0xFEAC,0,0}},     // thal
        {0x0631, new[]{0xFEAD,0xFEAE,0,0}},     // reh
        {0x0632, new[]{0xFEAF,0xFEB0,0,0}},     // zain
        {0x0633, new[]{0xFEB1,0xFEB2,0xFEB3,0xFEB4}}, // seen
        {0x0634, new[]{0xFEB5,0xFEB6,0xFEB7,0xFEB8}}, // sheen
        {0x0635, new[]{0xFEB9,0xFEBA,0xFEBB,0xFEBC}}, // sad
        {0x0636, new[]{0xFEBD,0xFEBE,0xFEBF,0xFEC0}}, // dad
        {0x0637, new[]{0xFEC1,0xFEC2,0xFEC3,0xFEC4}}, // tah
        {0x0638, new[]{0xFEC5,0xFEC6,0xFEC7,0xFEC8}}, // zah
        {0x0639, new[]{0xFEC9,0xFECA,0xFECB,0xFECC}}, // ain
        {0x063A, new[]{0xFECD,0xFECE,0xFECF,0xFED0}}, // ghain
        {0x0641, new[]{0xFED1,0xFED2,0xFED3,0xFED4}}, // feh
        {0x0642, new[]{0xFED5,0xFED6,0xFED7,0xFED8}}, // qaf
        {0x0643, new[]{0xFED9,0xFEDA,0xFEDB,0xFEDC}}, // kaf
        {0x0644, new[]{0xFEDD,0xFEDE,0xFEDF,0xFEE0}}, // lam
        {0x0645, new[]{0xFEE1,0xFEE2,0xFEE3,0xFEE4}}, // meem
        {0x0646, new[]{0xFEE5,0xFEE6,0xFEE7,0xFEE8}}, // noon
        {0x0647, new[]{0xFEE9,0xFEEA,0xFEEB,0xFEEC}}, // heh
        {0x0648, new[]{0xFEED,0xFEEE,0,0}},     // waw
        {0x0649, new[]{0xFEEF,0xFEF0,0,0}},     // alef maksura
        {0x064A, new[]{0xFEF1,0xFEF2,0xFEF3,0xFEF4}}, // yeh
        {0x0671, new[]{0xFB50,0xFB51,0,0}},     // alef wasla
        {0x0679, new[]{0xFB66,0xFB67,0xFB68,0xFB69}}, // tteh
        {0x067E, new[]{0xFB56,0xFB57,0xFB58,0xFB59}}, // peh
        {0x0686, new[]{0xFB7A,0xFB7B,0xFB7C,0xFB7D}}, // tcheh
        {0x0688, new[]{0xFB88,0xFB89,0,0}},     // ddal
        {0x06A4, new[]{0xFB6A,0xFB6B,0xFB6C,0xFB6D}}, // veh
        {0x06A9, new[]{0xFB8E,0xFB8F,0xFB90,0xFB91}}, // keheh
        {0x06AF, new[]{0xFB92,0xFB93,0xFB94,0xFB95}}, // gaf
        {0x06BA, new[]{0xFB9E,0xFB9F,0,0}},     // noon ghunna
        {0x06BE, new[]{0xFBAA,0xFBAB,0xFBAC,0xFBAD}}, // heh doachashmee
        {0x06C1, new[]{0xFBA6,0xFBA7,0xFBA8,0xFBA9}}, // heh goal
        {0x06CC, new[]{0xFBFC,0xFBFD,0xFBFE,0xFBFF}}, // farsi yeh
        {0x06D2, new[]{0xFBAE,0xFBAF,0,0}}      // yeh barree
    };

    static bool IsMark(char c)
    {
        return (c >= 0x064B && c <= 0x065F) || c == 0x0670 || (c >= 0x06D6 && c <= 0x06ED) || c == 0x0640;
    }

    static bool IsMarkStrict(char c)   // harakat only: they travel with their letter
    {
        return (c >= 0x064B && c <= 0x065F) || c == 0x0670 || (c >= 0x06D6 && c <= 0x06ED);
    }

    static bool IsLetter(int c)
    {
        if (c == 0x0640) return true;
        return (c >= 0x0621 && c <= 0x063A) || (c >= 0x0641 && c <= 0x064A) ||
               (c >= 0x0671 && c <= 0x06D3) || (c >= 0x06FA && c <= 0x06FF) ||
               (c >= 0xFB50 && c <= 0xFEFC);
    }

    static bool IsDual(int c)
    {
        if (c == 0x0640) return true;
        int[] f;
        return Forms.TryGetValue(c, out f) && f[3] != 0;
    }

    static bool IsAlef(int c) { return c == 0x0622 || c == 0x0623 || c == 0x0625 || c == 0x0627; }

    static int LamAlef(int alef)
    {
        switch (alef)
        {
            case 0x0622: return 0xFEF5;
            case 0x0623: return 0xFEF7;
            case 0x0625: return 0xFEF9;
            default:     return 0xFEFB;
        }
    }

    static int FormOf(int c, bool joinPrev, bool joinNext)
    {
        int[] f;
        if (!Forms.TryGetValue(c, out f)) return 0;
        if (joinPrev && joinNext && f[3] != 0) return f[3];
        if (joinPrev && f[1] != 0) return f[1];
        if (joinNext && f[2] != 0) return f[2];
        return f[0];
    }

    public static bool HasArabic(string s)
    {
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if ((c >= 0x0600 && c <= 0x06FF) || (c >= 0xFB50 && c <= 0xFEFF)) return true;
        }
        return false;
    }

    // shape one token (a word) and lay its runs out for a left-to-right renderer
    static string ShapeToken(string tok)
    {
        var bases = new List<int>();
        var marks = new List<string>();
        for (int i = 0; i < tok.Length; i++)
        {
            char c = tok[i];
            if (IsMarkStrict(c) && bases.Count > 0) marks[bases.Count - 1] += c;
            else { bases.Add(c); marks.Add(""); }
        }

        var unit = new List<string>();
        var arab = new List<bool>();
        for (int i = 0; i < bases.Count; i++)
        {
            int b = bases[i];
            if (b == 0x0644 && i + 1 < bases.Count && IsAlef(bases[i + 1]))
            {
                int lig = LamAlef(bases[i + 1]);
                bool joinPrev = i > 0 && IsLetter(bases[i - 1]) && IsDual(bases[i - 1]);
                int code = joinPrev ? lig + 1 : lig;      // each pair is (isolated, final)
                unit.Add(((char)code).ToString() + marks[i] + marks[i + 1]);
                arab.Add(true);
                i++;
                continue;
            }
            if (IsLetter(b))
            {
                bool joinPrev = i > 0 && IsLetter(bases[i - 1]) && IsDual(bases[i - 1]);
                bool joinNext = IsDual(b) && i + 1 < bases.Count && IsLetter(bases[i + 1]);
                int code = FormOf(b, joinPrev, joinNext);
                unit.Add(((char)(code > 0 ? code : b)).ToString() + marks[i]);
                arab.Add(true);
            }
            else
            {
                unit.Add(((char)b).ToString() + marks[i]);
                arab.Add(false);
            }
        }

        var sb = new StringBuilder(unit.Count + 4);
        int end = unit.Count - 1;
        while (end >= 0)
        {
            int start = end;
            bool a = arab[end];
            while (start - 1 >= 0 && arab[start - 1] == a) start--;
            if (a) for (int k = end; k >= start; k--) sb.Append(unit[k]);
            else for (int k = start; k <= end; k++) sb.Append(unit[k]);
            end = start - 1;
        }
        return sb.ToString();
    }

    // shape + reorder one line for a left-to-right renderer.
    // Words are reordered right to left, each word is shaped on its own, and the exact spacing is kept,
    // so digits and Latin runs stay in reading order inside an Arabic sentence.
    public static string Fix(string s)
    {
        if (!On || string.IsNullOrEmpty(s) || !HasArabic(s)) return s;

        var toks = new List<string>();
        var isSpace = new List<bool>();
        var cur = new StringBuilder();
        bool? sp = null;
        for (int i = 0; i < s.Length; i++)
        {
            bool w = char.IsWhiteSpace(s[i]);
            if (sp == null || w == sp.Value) { cur.Append(s[i]); }
            else { toks.Add(cur.ToString()); isSpace.Add(sp.Value); cur.Length = 0; cur.Append(s[i]); }
            sp = w;
        }
        toks.Add(cur.ToString());
        isSpace.Add(sp.Value);

        var outSb = new StringBuilder(s.Length + 8);
        for (int i = toks.Count - 1; i >= 0; i--)
            outSb.Append(isSpace[i] ? toks[i] : ShapeToken(toks[i]));
        return outSb.ToString();
    }
}

// =========================================================
//  HUD strings. English stays the source of truth; the Arabic variant is used when Ar.On.
//  Digits stay western (0-9) on purpose: they read faster while the player is moving.
// =========================================================
public static class L
{
    public static string HP(int hp) { return Ar.On ? Ar.Fix("الصحة " + hp) : "HP " + hp; }

    public static string Counters(int wood, int stone, int dirt, int depth)
    {
        if (!Ar.On) return "wood " + wood + "   stone " + stone + "   dirt " + dirt + "   depth " + depth + " m";
        return Ar.Fix("خشب " + wood + "   حجر " + stone + "   طين " + dirt + "   العمق " + depth + " م");
    }

    public static string QuestChop(int wood)
    {
        return Ar.On ? Ar.Fix("المهمة: اقطع 8 خشب - " + wood + "/8") : "quest: chop 8 wood (" + wood + "/8)";
    }
    public static string QuestCraftTable()
    {
        return Ar.On ? Ar.Fix("المهمة: اصنع الطاولة - 8 خشب جاهز") : "quest: craft the table (8 wood ready)";
    }
    public static string QuestPlaceTable()
    {
        return Ar.On ? Ar.Fix("المهمة: ضع الطاولة على الأرض") : "quest: PLACE the table in the world";
    }
    public static string QuestDig(int depth)
    {
        return Ar.On ? Ar.Fix("المهمة: احفر حتى 40 م - العمق " + depth + " م") : "quest: dig to 40 m (depth " + depth + " m)";
    }
    public static string QuestPickaxe()
    {
        return Ar.On ? Ar.Fix("المهمة: اصنع الفأس الحجرية - 5 خشب و 3 حجر") : "quest: craft the stone pickaxe (5 wood + 3 stone)";
    }
    public static string QuestDone()
    {
        return Ar.On ? Ar.Fix("اكتملت المهمة - واصل الحفر") : "quest complete - keep digging";
    }

    public static string GotWood(int n)  { return Ar.On ? Ar.Fix("+1 خشب - لديك " + n)  : "+1 wood  (" + n + ")"; }
    public static string GotStone(int n) { return Ar.On ? Ar.Fix("+1 حجر - لديك " + n)  : "+1 stone  (" + n + ")"; }
    public static string GotDirt(int n)  { return Ar.On ? Ar.Fix("+1 طين - لديك " + n)  : "+1 dirt  (" + n + ")"; }
    public static string GotTable()      { return Ar.On ? Ar.Fix("التقطت الطاولة")       : "table picked up"; }

    public static string EightWood()     { return Ar.On ? Ar.Fix("8 خشب - اصنع الطاولة") : "8 wood - craft the table"; }
    public static string Deep40()        { return Ar.On ? Ar.Fix("وصلت إلى 40 م - اصنع الفأس الحجرية") : "40 m deep - craft the stone pickaxe"; }
    public static string Need8Wood(int w){ return Ar.On ? Ar.Fix("تحتاج 8 خشب - لديك " + w + "/8") : "need 8 wood (" + w + "/8)"; }
    public static string Crafted()       { return Ar.On ? Ar.Fix("الطاولة جاهزة - ضعها الآن") : "table crafted - now PLACE it in the world"; }
    public static string NoRoom()        { return Ar.On ? Ar.Fix("لا يوجد مكان أمامك - ابحث عن أرض فارغة") : "no room in front - find open ground"; }
    public static string Placed()        { return Ar.On ? Ar.Fix("تم وضع الطاولة. احفر حتى 40 م") : "table placed. now dig to 40 m"; }
    public static string NeedPick(int w, int s) { return Ar.On ? Ar.Fix("تحتاج 5 خشب و 3 حجر - لديك " + w + " و " + s) : "need 5 wood + 3 stone (have " + w + " / " + s + ")"; }
    public static string PickMade()      { return Ar.On ? Ar.Fix("الفأس الحجرية جاهزة - لكنها تتكسر بسرعة") : "stone pickaxe - stone now breaks fast"; }
    public static string Nothing()       { return Ar.On ? Ar.Fix("لا يوجد شيء لاستعماله الآن") : "nothing to use right now"; }

    public static string Use()   { return Ar.On ? Ar.Fix("استعمل") : "USE"; }
    public static string Craft() { return Ar.On ? Ar.Fix("اصنع")   : "CRAFT"; }
    public static string Place() { return Ar.On ? Ar.Fix("ضع")     : "PLACE"; }
}
