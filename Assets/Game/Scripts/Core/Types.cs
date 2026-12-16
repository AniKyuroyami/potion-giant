using System;
using System.Collections.Generic;
using UnityEngine;

namespace PotionGiant
{
    /// <summary>The eight potions. Order = unlock order and index into tables (PotionCatalog.Count entries).</summary>
    public enum PotionType { Red = 0, Blue = 1, Yellow = 2, Green = 3, White = 4, Purple = 5, Orange = 6, Teal = 7 }

    public enum WeatherKind { Clear = 0, Overcast = 1, Rain = 2, Fog = 3, Storm = 4, Snow = 5 }

    /// <summary>Run state machine. Idle = no run (menu / before start). Wave covers tell, flight and disasters.</summary>
    public enum RunPhase { Idle, Countdown, Wave, Calm, Dead, Banked }

    public enum DamageKind
    {
        Fire, Drowning, Lightning, Acid, Cold, Crush, Fissure, Boulder, ElectrifiedWater, AcidWater, PotionPool, Meteor, Tornado, Other,
    }

    public enum PerkId { DoubleJump = 0, GasMask = 1, WarmCoat = 2, RubberBoots = 3, LuckyCharm = 4, SecondWind = 5 }

    public enum ObjectiveState { Active, Completed, Failed }

    public enum Sfx
    {
        UiClick, UiHover, Coin, Bank, LevelUp, Hurt, Death, Revive, Countdown, Warning,
        PotionRaise, PotionThrow, PotionSmash, Thunder, StrikeWarn, Collapse, Fissure, BoulderRoll, IceCrack, Splash, Ignite, Steam, Taunt,
        MeteorWhistle, MeteorImpact, TornadoFling,
        // footsteps (three variants each, the audio service alternates them), landing from a jump, a tired breath
        FootGrass, FootStone, FootWood, FootSand, FootWater, FootSnow, Land, Breath,
        // the giant, the tension layer
        GiantRoar, GiantLaugh, GiantStomp, ImpactBoom, Heartbeat, CloseCall,
    }

    public enum LoopSfx { Rain, Wind, Fire, Flood, Quake, Blizzard, Acid, Tornado }

    /// <summary>One potion from tell to the end of its disaster.</summary>
    public class PotionThrow
    {
        public int id;
        public PotionType type;
        public Region region;
        public Vector3 target;          // landing point on the ground
        public int wave;
        public float intensity;         // 1 + 0.12 * (wave - 1): applies to damage and spawn rates, never durations
        public float tellDuration;
        public float flightDuration;
        public bool colourHidden;       // fog: bottle colour unreadable, HUD shows "?" until it lands
        public bool landed;
        public bool ended;
        public Disaster disaster;       // set when it lands
    }

    public struct DamageInfo
    {
        public float amount;
        public DamageKind kind;
        public bool hasSource;
        public Vector3 source;          // world position the damage came from (for the HUD direction marker)

        public DamageInfo(float amount, DamageKind kind)
        {
            this.amount = amount; this.kind = kind; hasSource = false; source = Vector3.zero;
        }

        public DamageInfo(float amount, DamageKind kind, Vector3 source)
        {
            this.amount = amount; this.kind = kind; hasSource = true; this.source = source;
        }

        /// <summary>Which potion a damage kind belongs to (for stats and tips). Other kinds map to the closest potion.</summary>
        public static PotionType PotionOf(DamageKind kind)
        {
            switch (kind)
            {
                case DamageKind.Fire: return PotionType.Red;
                case DamageKind.Drowning: return PotionType.Blue;
                case DamageKind.Lightning:
                case DamageKind.ElectrifiedWater: return PotionType.Yellow;
                case DamageKind.Acid:
                case DamageKind.AcidWater: return PotionType.Green;
                case DamageKind.Cold: return PotionType.White;
                case DamageKind.Meteor: return PotionType.Orange;
                case DamageKind.Tornado: return PotionType.Teal;
                default: return PotionType.Purple;
            }
        }
    }

    /// <summary>What the weather currently does to play. Neutral defaults = Clear.</summary>
    [Serializable]
    public struct WeatherModifiers
    {
        public float visibility;             // metres
        public float fireSpreadIntervalMul;  // rain 2 (spreads half as often)
        public float fireBurnTimeMul;        // rain 0.7, snow 0.8
        public float floodRiseSpeedMul;      // rain 1.25
        public float lightningRateMul;       // storm 1.5
        public float coldFillMul;            // snow 1.5
        public float colourReadRange;        // fog 60 m; float.MaxValue otherwise
        public float windSpeed;              // storm 1.5 m/s (the weather system doubles it on the cliffs)
        public bool pondsFrozen;             // snow
        public bool strayLightning;          // true: the storm adds its own stray strikes

        public static WeatherModifiers Neutral
        {
            get
            {
                return new WeatherModifiers
                {
                    visibility = 400f, fireSpreadIntervalMul = 1f, fireBurnTimeMul = 1f, floodRiseSpeedMul = 1f,
                    lightningRateMul = 1f, coldFillMul = 1f, colourReadRange = float.MaxValue, windSpeed = 0f,
                    pondsFrozen = false, strayLightning = false,
                };
            }
        }
    }

    /// <summary>Optional per-wave bonus objective (+50% coins for that wave).</summary>
    public class BonusObjective
    {
        public string text = "";
        public ObjectiveState state = ObjectiveState.Active;
        public float progress01;        // optional, for the HUD
    }

    /// <summary>Everything the end screen needs.</summary>
    public class RunSummary
    {
        public bool died;
        public bool banked;
        public bool daily;
        public int waveReached;
        public int potionsSurvived;
        public float secondsSurvived;
        public int coinsEarned;         // unbanked total at the end of the run
        public int coinsKept;
        public int coinsLost;
        public int xpGained;
        public int levelBefore;
        public int levelAfter;
        public float levelProgress01;   // after the run
        public int xpToNextLevel;       // after the run; 0 at max level
        public string nextUnlock = "";  // what the next level gives
        public List<string> newUnlocks = new List<string>();
        public bool hasKiller;
        public DamageKind killedBy;
        public PotionType killerPotion;
        public string killerText = "";  // "Burned in the forest fire"
        public string tip = "";         // one-line tip for that potion
        public bool newBestWave;
        public int bestWave;
        public int dailyBest;
    }
}
