using UnityEditor;
using UnityEngine;

namespace PotionGiant.EditorTools
{
    /// <summary>
    /// Order 400, both scenes. Creates / updates the eight PotionDefinition assets from PotionCatalog, stores them in
    /// the database, draws the potion and perk icons (Assets/Game/Textures/Icons/potion_*.png, perk_*.png) and adds
    /// Systems/Progression. Later parts load icons with UiKit.Icon(ProgressionPart.PotionIconName(type)) etc.
    /// </summary>
    public class ProgressionPart : IScenePart
    {
        public const string PotionsDir = SceneContext.DataDir + "/Potions";
        public const string UnknownPotionIcon = "potion_unknown";
        const int IconSize = 128;

        public int Order { get { return 400; } }
        public bool AppliesTo(SceneKind kind) { return true; }

        public static string PotionIconName(PotionType type) { return "potion_" + type; }
        public static string PerkIconName(PerkId perk) { return "perk_" + perk; }

        public void Build(SceneContext ctx)
        {
            // The Game scene is always built first, so the menu pass only redraws an icon that is missing.
            PotionDefinition[] potions = BuildPotions(ctx.IsGame);
            ctx.database.potions = potions;
            EditorUtility.SetDirty(ctx.database);
            Icon(UnknownPotionIcon, ctx.IsGame, UnknownPixel);
            for (int i = 0; i < ProgressionRules.PerkCount; i++)
            {
                var perk = (PerkId)i;
                Icon(PerkIconName(perk), ctx.IsGame, (u, v) => PerkPixel(perk, u, v));
            }

            ctx.Create("Progression", ctx.systems).AddComponent<Progression>();
        }

        static PotionDefinition[] BuildPotions(bool redraw)
        {
            SceneContext.EnsureFolder(PotionsDir);
            var potions = new PotionDefinition[PotionCatalog.Count];
            // Icons first: importing a texture can unload data assets that were loaded just before it.
            for (int i = 0; i < potions.Length; i++)
            {
                var type = (PotionType)i;
                Icon(PotionIconName(type), redraw, (u, v) => PotionPixel(type, u, v));
            }
            for (int i = 0; i < potions.Length; i++)
            {
                var type = (PotionType)i;
                PotionDefinition d = SceneContext.LoadOrCreate<PotionDefinition>(PotionsDir + "/Potion_" + type + ".asset");
                d.type = type;
                d.displayName = PotionCatalog.Name(type);
                d.disasterName = PotionCatalog.DisasterName(type);
                d.color = PotionCatalog.Color(type);
                d.unlockLevel = PotionCatalog.UnlockLevel(type);
                d.safeHint = PotionCatalog.SafeHint(type);
                d.deadlyHint = PotionCatalog.DeadlyHint(type);
                d.deathTip = PotionCatalog.DeathTip(type);
                d.icon = Icon(PotionIconName(type), false, (u, v) => PotionPixel(type, u, v));
                EditorUtility.SetDirty(d);
                potions[i] = d;
            }
            return potions;
        }

        static Sprite Icon(string name, bool redraw, System.Func<float, float, Color> pixel)
        {
            if (!redraw)
            {
                Sprite existing = UiKit.Icon(name);
                if (existing != null) return existing;
            }
            return UiKit.MakeIcon(name, IconSize, pixel);
        }

        // ------------------------------------------------ potion icons ------------------------------------------------
        // Shapes are signed distances in icon units (0..1, v up): negative inside. Cover() turns them into soft coverage.

        static readonly Color Ink = new Color(0.10f, 0.07f, 0.14f, 1f);
        static readonly Color Cork = new Color(0.72f, 0.52f, 0.32f, 1f);
        static readonly Color Clear = new Color(0.10f, 0.07f, 0.14f, 0f);
        static readonly Color Grey = new Color(0.58f, 0.60f, 0.66f, 1f);
        const float BodyX = 0.5f, BodyY = 0.365f, BodyR = 0.295f;

        /// <summary>A corked flask in the potion's colour with its disaster's emblem, so it also reads without colour.</summary>
        public static Color PotionPixel(PotionType type, float u, float v)
        {
            Color c = PotionCatalog.Color(type);
            Color icon = Flask(u, v, c);
            float luma = 0.21f * c.r + 0.72f * c.g + 0.07f * c.b;
            Color mark = luma < 0.6f ? Color.white : type == PotionType.White ? new Color(0.22f, 0.42f, 0.72f) : Color.Lerp(c, Color.black, 0.72f);
            return Paint(icon, mark, Cover(Emblem(type, u - BodyX, v - (BodyY - 0.01f))));
        }

        /// <summary>Grey flask with a question mark: the potion's colour cannot be read through the fog.</summary>
        public static Color UnknownPixel(float u, float v)
        {
            Color icon = Flask(u, v, Grey);
            float x = u - BodyX, y = v - (BodyY - 0.01f);
            // The hook of the question mark is a ring with its lower left quarter cut away.
            float ring = Mathf.Abs(Length(x, y - 0.075f) - 0.075f) - 0.026f;
            if (x < 0f && y < 0.075f) ring = Length(x + 0.075f, y - 0.075f) - 0.026f;
            float mark = Mathf.Min(ring, Line(x, y, 0f, 0f, 0f, -0.05f, 0.026f));
            mark = Mathf.Min(mark, Length(x, y + 0.125f) - 0.032f);
            return Paint(icon, Color.white, Cover(mark));
        }

        static Color Flask(float u, float v, Color c)
        {
            float body = Length(u - BodyX, v - BodyY) - BodyR;
            float neck = Box(u, v, 0.5f, 0.69f, 0.088f, 0.10f, 0.01f);
            float lip = Box(u, v, 0.5f, 0.795f, 0.128f, 0.032f, 0.025f);
            float cork = Box(u, v, 0.5f, 0.875f, 0.075f, 0.065f, 0.02f);
            float glass = Mathf.Min(body, neck);
            float all = Mathf.Min(Mathf.Min(glass, lip), cork);

            Color icon = Paint(Clear, Ink, Cover(all - 0.035f));
            icon = Paint(icon, Cork, Cover(cork));
            Color pale = Color.Lerp(c, Color.white, 0.55f);
            icon = Paint(icon, pale, Cover(glass));
            // Liquid with a wavy surface, darker towards the lower right.
            float surface = v - (0.515f + 0.018f * Mathf.Sin((u - 0.5f) * 22f));
            icon = Paint(icon, c, Cover(Mathf.Max(body + 0.022f, surface)));
            float shade = Mathf.Max(body + 0.022f, 0.262f - Length(u - 0.455f, v - 0.425f));
            icon = Paint(icon, Color.Lerp(c, Color.black, 0.28f), Cover(Mathf.Max(shade, surface)));
            // Lip ring between the neck and the cork.
            icon = Paint(icon, Ink, Cover(lip - 0.018f));
            icon = Paint(icon, pale, Cover(lip));
            // Highlights: a curved streak on the left shoulder, a dot below it and a glint on the neck.
            float arc = Mathf.Max(Mathf.Abs(Length(u - BodyX, v - BodyY) - 0.235f) - 0.020f, Length(u - 0.315f, v - 0.515f) - 0.085f);
            float shine = Mathf.Min(arc, Length(u - 0.262f, v - 0.385f) - 0.020f);
            shine = Mathf.Min(shine, Line(u, v, 0.455f, 0.66f, 0.455f, 0.725f, 0.014f));
            return Paint(icon, Color.white, Cover(shine) * 0.9f);
        }

        static readonly Vector2[] boltShape =
        {
            new Vector2(0.035f, 0.165f), new Vector2(-0.095f, -0.025f), new Vector2(-0.015f, -0.025f),
            new Vector2(-0.045f, -0.165f), new Vector2(0.095f, 0.035f), new Vector2(0.012f, 0.035f),
        };
        static readonly Vector2[] flameShape =
        {
            new Vector2(0.015f, 0.175f), new Vector2(-0.035f, 0.085f), new Vector2(-0.075f, 0.045f), new Vector2(-0.105f, -0.03f),
            new Vector2(-0.095f, -0.09f), new Vector2(-0.05f, -0.135f), new Vector2(0.05f, -0.135f), new Vector2(0.095f, -0.09f),
            new Vector2(0.105f, -0.02f), new Vector2(0.075f, 0.06f), new Vector2(0.05f, 0.02f), new Vector2(0.035f, 0.10f),
        };
        static readonly Vector2[] flameCore =
        {
            new Vector2(0.005f, 0.03f), new Vector2(-0.045f, -0.05f), new Vector2(-0.035f, -0.095f), new Vector2(0.035f, -0.095f), new Vector2(0.045f, -0.05f),
        };

        static float Emblem(PotionType type, float x, float y)
        {
            float d;
            switch (type)
            {
                case PotionType.Red:
                    return Mathf.Max(Polygon(x, y, flameShape) - 0.008f, -(Polygon(x, y, flameCore) - 0.006f));

                case PotionType.Blue:   // two waves
                    float wave = 0.030f * Mathf.Sin(x * 34f);
                    d = Mathf.Min(Mathf.Abs(y - 0.045f - wave), Mathf.Abs(y + 0.055f - wave)) * 0.75f - 0.021f;
                    return Mathf.Max(d, Mathf.Abs(x) - 0.155f);

                case PotionType.Yellow:
                    return Polygon(x, y, boltShape) - 0.008f;

                case PotionType.Green:  // a cloud hanging low
                    d = Length(x + 0.075f, y + 0.005f) - 0.058f;
                    d = Mathf.Min(d, Length(x - 0.005f, y - 0.045f) - 0.078f);
                    d = Mathf.Min(d, Length(x - 0.085f, y + 0.002f) - 0.054f);
                    d = Mathf.Min(d, Line(x, y, -0.08f, -0.03f, 0.09f, -0.03f, 0.036f));
                    return Mathf.Min(d, Line(x, y, -0.055f, -0.115f, 0.065f, -0.115f, 0.017f));

                case PotionType.White:  // snowflake
                    d = 1f;
                    for (int i = 0; i < 6; i++)
                    {
                        float a = i * Mathf.PI / 3f + Mathf.PI / 6f;
                        float cx = Mathf.Cos(a), cy = Mathf.Sin(a);
                        d = Mathf.Min(d, Line(x, y, 0f, 0f, cx * 0.145f, cy * 0.145f, 0.015f));
                        float bx = cx * 0.085f, by = cy * 0.085f;
                        d = Mathf.Min(d, Line(x, y, bx, by, bx + Mathf.Cos(a + 0.9f) * 0.055f, by + Mathf.Sin(a + 0.9f) * 0.055f, 0.012f));
                        d = Mathf.Min(d, Line(x, y, bx, by, bx + Mathf.Cos(a - 0.9f) * 0.055f, by + Mathf.Sin(a - 0.9f) * 0.055f, 0.012f));
                    }
                    return d;

                case PotionType.Purple: // the ground splitting open
                    d = Line(x, y, -0.165f, 0.085f, -0.055f, 0.085f, 0.020f);
                    d = Mathf.Min(d, Line(x, y, 0.055f, 0.085f, 0.165f, 0.085f, 0.020f));
                    d = Mathf.Min(d, Line(x, y, -0.055f, 0.085f, 0.030f, 0.015f, 0.020f));
                    d = Mathf.Min(d, Line(x, y, 0.030f, 0.015f, -0.035f, -0.050f, 0.020f));
                    d = Mathf.Min(d, Line(x, y, -0.035f, -0.050f, 0.015f, -0.140f, 0.018f));
                    return Mathf.Min(d, Line(x, y, 0.055f, 0.085f, 0.085f, 0.045f, 0.018f));

                case PotionType.Orange: // a falling rock with its trail
                    d = Length(x + 0.055f, y + 0.060f) - 0.078f;
                    d = Mathf.Min(d, Line(x, y, 0.030f, 0.030f, 0.130f, 0.130f, 0.018f));
                    d = Mathf.Min(d, Line(x, y, -0.035f, 0.060f, 0.045f, 0.140f, 0.015f));
                    return Mathf.Min(d, Line(x, y, 0.060f, -0.035f, 0.140f, 0.045f, 0.015f));

                default:                // Teal: a funnel of shrinking bands
                    d = Line(x, y, -0.135f, 0.120f, 0.135f, 0.120f, 0.020f);
                    d = Mathf.Min(d, Line(x, y, -0.085f, 0.060f, 0.110f, 0.060f, 0.019f));
                    d = Mathf.Min(d, Line(x, y, -0.065f, 0.000f, 0.060f, 0.000f, 0.018f));
                    d = Mathf.Min(d, Line(x, y, -0.020f, -0.060f, 0.055f, -0.060f, 0.017f));
                    return Mathf.Min(d, Line(x, y, 0.000f, -0.120f, 0.025f, -0.120f, 0.016f));
            }
        }

        // ------------------------------------------------ perk icons ------------------------------------------------

        const float GlyphScale = 1.22f;

        static readonly Color[] perkColors =
        {
            new Color(0.25f, 0.62f, 0.95f), new Color(0.38f, 0.68f, 0.24f), new Color(0.92f, 0.42f, 0.20f),
            new Color(0.95f, 0.74f, 0.14f), new Color(0.12f, 0.64f, 0.46f), new Color(0.90f, 0.25f, 0.42f),
        };

        static readonly Vector2[] coatShape =
        {
            new Vector2(-0.075f, 0.215f), new Vector2(-0.175f, 0.165f), new Vector2(-0.245f, -0.075f), new Vector2(-0.175f, -0.100f),
            new Vector2(-0.130f, 0.030f), new Vector2(-0.145f, -0.220f), new Vector2(0.145f, -0.220f), new Vector2(0.130f, 0.030f),
            new Vector2(0.175f, -0.100f), new Vector2(0.245f, -0.075f), new Vector2(0.175f, 0.165f), new Vector2(0.075f, 0.215f),
            new Vector2(0.000f, 0.135f),
        };
        static readonly Vector2[] bootShape =
        {
            new Vector2(-0.110f, 0.215f), new Vector2(-0.110f, -0.125f), new Vector2(0.195f, -0.125f), new Vector2(0.185f, -0.045f),
            new Vector2(0.120f, -0.005f), new Vector2(0.055f, 0.020f), new Vector2(0.050f, 0.215f),
        };

        /// <summary>White glyph on a round badge, one colour and one shape per perk.</summary>
        public static Color PerkPixel(PerkId perk, float u, float v)
        {
            Color c = perkColors[(int)perk];
            float disc = Length(u - 0.5f, v - 0.5f);
            Color icon = Paint(Clear, Ink, Cover(disc - 0.485f));
            icon = Paint(icon, Color.Lerp(c, Color.black, 0.22f), Cover(disc - 0.445f));
            icon = Paint(icon, c, Cover(Length(u - 0.5f, v - 0.525f) - 0.415f));
            float x = (u - 0.5f) / GlyphScale, y = (v - 0.5f) / GlyphScale;
            float cut;
            float glyph = PerkGlyph(perk, x, y, out cut) * GlyphScale;
            cut *= GlyphScale;
            icon = Paint(icon, Color.Lerp(c, Color.black, 0.45f), Cover(PerkGlyph(perk, x - 0.012f, y + 0.022f, out _) * GlyphScale) * 0.6f);
            icon = Paint(icon, Color.white, Cover(glyph));
            return Paint(icon, Color.Lerp(c, Color.black, 0.45f), Cover(Mathf.Max(cut, glyph)));
        }

        /// <summary>Distance to the glyph; cut is the detail drawn dark inside it (1 = none).</summary>
        static float PerkGlyph(PerkId perk, float x, float y, out float cut)
        {
            cut = 1f;
            float ax = Mathf.Abs(x);
            float d;
            switch (perk)
            {
                case PerkId.DoubleJump:     // two chevrons pointing up
                    d = Line(ax, y, 0f, 0.185f, 0.165f, 0.035f, 0.040f);
                    return Mathf.Min(d, Line(ax, y, 0f, 0.010f, 0.165f, -0.140f, 0.040f));

                case PerkId.GasMask:        // face piece, round eyes, filter in front
                    d = Box(x, y, 0f, 0.060f, 0.175f, 0.150f, 0.110f);
                    d = Mathf.Min(d, Length(x, y + 0.125f) - 0.105f);
                    cut = Length(ax - 0.080f, y - 0.085f) - 0.054f;
                    cut = Mathf.Min(cut, Mathf.Abs(Length(x, y + 0.125f) - 0.075f) - 0.012f);
                    cut = Mathf.Min(cut, Line(x, y, -0.030f, -0.125f, 0.030f, -0.125f, 0.011f));
                    return d;

                case PerkId.WarmCoat:
                    d = Polygon(x, y, coatShape) - 0.010f;
                    cut = Line(x, y, 0f, 0.125f, 0f, -0.215f, 0.009f);
                    cut = Mathf.Min(cut, Length(x - 0.045f, y - 0.040f) - 0.016f);
                    cut = Mathf.Min(cut, Length(x - 0.045f, y + 0.045f) - 0.016f);
                    cut = Mathf.Min(cut, Length(x - 0.045f, y + 0.130f) - 0.016f);
                    return d;

                case PerkId.RubberBoots:
                    d = Mathf.Min(Polygon(x, y, bootShape) - 0.015f, Line(x, y, -0.105f, -0.165f, 0.195f, -0.165f, 0.030f));
                    cut = Mathf.Abs(y - 0.155f) - 0.010f;
                    cut = Mathf.Min(cut, Mathf.Abs(y + 0.140f) - 0.007f);
                    return d;

                case PerkId.LuckyCharm:     // four-leaf clover
                    float lx = ax, ly = Mathf.Abs(y - 0.030f);
                    d = Mathf.Min(Length(lx - 0.062f, ly - 0.128f) - 0.066f, Length(lx - 0.128f, ly - 0.062f) - 0.066f);
                    d = Mathf.Min(d, Box(lx, ly, 0.070f, 0.070f, 0.050f, 0.050f, 0.02f));
                    d = Mathf.Min(d, Line(x, y, 0f, 0.030f, 0.030f, -0.110f, 0.017f));
                    d = Mathf.Min(d, Line(x, y, 0.030f, -0.110f, 0.085f, -0.205f, 0.017f));
                    cut = Line(lx, ly, 0.012f, 0.012f, 0.095f, 0.095f, 0.008f);
                    return d;

                default:                    // SecondWind: a heart with a plus
                    d = Length(ax - 0.092f, y - 0.075f) - 0.112f;
                    d = Mathf.Min(d, Polygon(ax, y, heartTip));
                    cut = Mathf.Min(Line(x, y, -0.070f, 0.010f, 0.070f, 0.010f, 0.022f), Line(x, y, 0f, -0.060f, 0f, 0.080f, 0.022f));
                    return d;
            }
        }

        // Right half of the heart below its lobes (x is mirrored); the top corner sits inside the lobe.
        static readonly Vector2[] heartTip =
        {
            new Vector2(-0.10f, 0.120f), new Vector2(0.092f, 0.120f), new Vector2(0.178f, 0.003f), new Vector2(0.000f, -0.205f), new Vector2(-0.10f, -0.205f),
        };

        // ------------------------------------------------ drawing helpers ------------------------------------------------

        const float Soft = 0.014f;

        static float Cover(float distance) { return Mathf.Clamp01(0.5f - distance / Soft); }

        static float Length(float x, float y) { return Mathf.Sqrt(x * x + y * y); }

        /// <summary>Distance to a rounded box.</summary>
        static float Box(float x, float y, float cx, float cy, float halfW, float halfH, float round)
        {
            float dx = Mathf.Abs(x - cx) - halfW + round, dy = Mathf.Abs(y - cy) - halfH + round;
            return Length(Mathf.Max(dx, 0f), Mathf.Max(dy, 0f)) + Mathf.Min(Mathf.Max(dx, dy), 0f) - round;
        }

        /// <summary>Distance to a thick line with round ends.</summary>
        static float Line(float x, float y, float ax, float ay, float bx, float by, float radius)
        {
            float ex = bx - ax, ey = by - ay, px = x - ax, py = y - ay;
            float len = ex * ex + ey * ey;
            float t = len > 1e-9f ? Mathf.Clamp01((px * ex + py * ey) / len) : 0f;
            return Length(px - ex * t, py - ey * t) - radius;
        }

        /// <summary>Signed distance to a closed polygon (any winding, concave allowed).</summary>
        static float Polygon(float x, float y, Vector2[] p)
        {
            float best = float.MaxValue;
            bool inside = false;
            for (int i = 0, j = p.Length - 1; i < p.Length; j = i++)
            {
                best = Mathf.Min(best, Line(x, y, p[i].x, p[i].y, p[j].x, p[j].y, 0f));
                if ((p[i].y > y) != (p[j].y > y) && x < (p[j].x - p[i].x) * (y - p[i].y) / (p[j].y - p[i].y) + p[i].x) inside = !inside;
            }
            return inside ? -best : best;
        }

        /// <summary>Paints a colour over another with the given coverage, keeping straight (not premultiplied) alpha.</summary>
        static Color Paint(Color under, Color over, float coverage)
        {
            float a = coverage * over.a;
            if (a <= 0f) return under;
            float outA = a + under.a * (1f - a);
            float k = a / outA;
            return new Color(under.r + (over.r - under.r) * k, under.g + (over.g - under.g) * k, under.b + (over.b - under.b) * k, outA);
        }
    }
}
