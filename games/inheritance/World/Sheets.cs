namespace Inheritance;

/// <summary>
/// The layout of every sprite sheet, shared by the game (to pick frames) and the Baker tool (to draw them),
/// so the two can't drift apart. All world art is 32×32 cells unless noted.
/// </summary>
public static class Sheets
{
    public const int Cell = 32;

    // --- Characters: layered sheets. Each variant is one row of Directions × Poses frames. ---
    /// <summary>Facing: down, left, right, up.</summary>
    public const int Directions = 4;
    /// <summary>Poses per direction: idle, walk A, walk B, attack, down (knocked out or dead).</summary>
    public const int Poses = 5;
    public const int FramesPerVariant = Directions * Poses;
    public const int PoseIdle = 0, PoseWalkA = 1, PoseWalkB = 2, PoseAttack = 3, PoseDown = 4;

    public const int SkinTones = 6;
    public const int ClothColors = 8;
    public const int TorsoStyles = 4;   // suit, jacket, hoodie, armour
    public const int HairStyles = 5;    // shaved, short, long, mohawk, bun
    public const int HairColors = 6;
    public const int CyberStyles = 3;   // eyes, arm, face plate
    public const int GearKinds = 5;     // pistol, smg, rifle, blade, baton

    public static readonly string[] SkinHex = ["#f1c9a5", "#d9a47a", "#b57a50", "#8d5534", "#5e3621", "#c9d2e0"];
    public static readonly string[] ClothHex = ["#22232b", "#e8e6e3", "#b3263c", "#2a6fdb", "#3a7d44", "#e0a81c", "#7a3e9d", "#3a4048"];
    public static readonly string[] HairHex = ["#1c1a1a", "#5a3a22", "#c9a45c", "#d6d6d6", "#ff4fa3", "#36e0ff"];

    public const string Body = "body.png", Legs = "legs.png", Torso = "torso.png", Hair = "hair.png", Cyber = "cyber.png", Gear = "gear.png";
    public const string Drones = "drones.png", Tiles = "tiles.png", PropSheet = "props.png", DecalSheet = "decals.png", Effects = "fx.png";

    public static int Frame(int variant, int direction, int pose) => variant * FramesPerVariant + direction * Poses + pose;

    // --- Drones: models × marks, same direction/pose layout as characters. ---
    public static readonly string[] DroneModels = ["hover", "crawler", "quad"];
    public const int DroneMarks = 3;

    // --- Tiles: one row per biome. ---
    public static readonly string[] Biomes = ["street", "alley", "sewer", "roof", "shop", "corp", "bar", "apartment", "ruin", "clinic"];
    public const int TileColumns = 16;
    public const int FloorVariants = 3;           // columns 0-2; column 3 is the "alt" floor (',': road, carpet, rug)
    public const int AltFloor = 3;
    public const int WallVariants = 4;            // columns 4-7
    public const int WindowWall = 8, Water = 9;
    public const int ExitDoor = 10, ExitBackdoor = 11, ExitGrate = 12, ExitLadder = 13, ExitStairs = 14, ExitStreet = 15;

    public static int Biome(string biome) => Math.Max(0, Array.IndexOf(Biomes, biome));

    public static int ExitColumn(string kind) => kind switch
    {
        "door" => ExitDoor,
        "backdoor" => ExitBackdoor,
        "grate" => ExitGrate,
        "ladder" => ExitLadder,
        "stairs" => ExitStairs,
        _ => ExitStreet,
    };

    // --- Props: two animation frames each. ---
    public static readonly string[] Props =
        ["crate", "terminal", "counter", "bed", "sign", "wreck", "vending", "plant", "table", "chair", "barrel", "dumpster", "shelf", "couch", "debris", "fire", "pipe", "safe"];

    public static int Prop(string kind, int frame) => Math.Max(0, Array.IndexOf(Props, kind)) * 2 + frame % 2;

    // --- Decals (detail drawn over tiles, chosen by seed). ---
    public const int Grime = 0, Cracks = 4, Graffiti = 8, Puddle = 14, Trash = 16, Neon = 20, Blood = 24, Scorch = 26;
    public const int DecalCount = 28;

    // --- Greebles: small structural details laid over floors and walls to break up the tile grid. ---
    public const string GreebleSheet = "greebles.png";

    /// <summary>Floor greebles, seen from above: drawn at any of 8 orientations and nudged off the grid.</summary>
    public static readonly string[] FloorGreebles =
        ["manhole", "drain", "patch", "slab", "vent", "cables", "pebbles", "rocks", "weeds", "moss", "bolts", "hazard", "papers", "scuffs", "stain", "socket"];

    /// <summary>Wall greebles, seen face on: upright, mirrored at most.</summary>
    public static readonly string[] WallGreebles =
        ["vent", "ac", "box", "pipe", "poster", "flyers", "torn", "lamp", "stickers", "plate", "cable", "camera", "fuse", "moss", "drip", "plaque"];

    public static int FloorGreeble(string name) => Array.IndexOf(FloorGreebles, name);

    public static int WallGreeble(string name) => FloorGreebles.Length + Array.IndexOf(WallGreebles, name);

    // --- Effects. ---
    public const int FxMuzzle = 0, FxSpark = 2, FxExplosion = 4, FxSmoke = 10, FxTracer = 14, FxSplat = 15,
        FxRing = 16, FxReticle = 17, FxMarker = 18, FxInteract = 19;
    public const int FxCount = 20;

    // --- Cutscene. ---
    public const int AircarW = 64, AircarH = 32, AircarFrames = 4;
    public const int TowerW = 160, TowerH = 320, TowerFrames = 4;
    /// <summary>Sky layers (far, mid, near) and the street: one frame per light — the city lit, blacked out, at dawn.</summary>
    public const int SkyW = 640, SkyH = 360, SkyFrames = 3;
    public const int SkyLit = 0, SkyDark = 1, SkyDawn = 2;
    /// <summary>The attacker's tower in the endings: lit, gone dark (ruin), broadcasting (exposure), top floor blown (blood).</summary>
    public const int VantaLit = 0, VantaDark = 1, VantaBroadcast = 2, VantaBlown = 3;
    public const int GunshipW = 96, GunshipH = 48, GunshipFrames = 2;
}
