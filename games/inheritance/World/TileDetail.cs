namespace Inheritance;

/// <summary>
/// Texture detail by deterministic layering: which floor and wall variant a tile uses, and which decals (grime,
/// cracks, graffiti, puddles, trash, neon) sit on top. Only Seed hashes of (place, x, y) are used — never Dice — so
/// a place looks exactly the same on every visit and every load, while worn places get dirtier than corporate ones.
/// </summary>
public static class TileDetail
{
    public static int FloorVariant(long placeSeed, int x, int y) => (int)(Seed.Of(placeSeed, x, y, "floor") % Sheets.FloorVariants);

    public static int WallVariant(long placeSeed, int x, int y)
    {
        var v = Seed.Of(placeSeed, x, y, "wall") % 10;
        return v < 6 ? 0 : v < 8 ? 1 : v < 9 ? 2 : 3;
    }

    /// <summary>
    /// Every tile's frames for a place, indexed y * width + x: first the tile in tiles.png (biome row included),
    /// then decals in decals.png. Pure function of the place and its seed.
    /// </summary>
    public static int[][] Layers(Place place, long seed)
    {
        var biomeRow = Sheets.Biome(place.Biome) * Sheets.TileColumns;
        var layers = new int[place.Width * place.Height][];
        for (var y = 0; y < place.Height; y++)
        {
            for (var x = 0; x < place.Width; x++)
            {
                var c = LocationGen.Tile(place, x, y);
                var col = c switch
                {
                    ',' => Sheets.AltFloor,
                    '#' => 4 + WallVariant(seed, x, y),
                    'W' => Sheets.WindowWall,
                    '~' => Sheets.Water,
                    _ => FloorVariant(seed, x, y),
                };
                layers[y * place.Width + x] = [biomeRow + col, .. Decals(seed, x, y, c, place.Biome, place.Wear)];
            }
        }
        return layers;
    }

    /// <summary>A greeble to draw: a frame in greebles.png at a position in tiles (its cell's top left), turned and mirrored.</summary>
    public readonly record struct Greeble(int Frame, float X, float Y, float Rotation, bool Flip);

    /// <summary>Which greebles each biome uses on its floors and walls, and how often (per floor tile; walls a little more).</summary>
    static readonly Dictionary<string, (string[] Floor, string[] Wall, double Density)> GreebleSets = new()
    {
        ["street"] = (["manhole", "drain", "patch", "slab", "cables", "bolts", "scuffs", "stain", "pebbles"], ["poster", "flyers", "stickers", "ac", "box", "lamp", "pipe", "cable", "plaque"], 0.16),
        ["alley"] = (["drain", "patch", "pebbles", "rocks", "weeds", "papers", "scuffs", "stain"], ["ac", "pipe", "box", "torn", "flyers", "cable", "drip", "moss", "vent"], 0.2),
        ["sewer"] = (["drain", "weeds", "moss", "pebbles", "rocks", "bolts", "cables"], ["pipe", "moss", "drip", "plate", "lamp", "vent"], 0.2),
        ["roof"] = (["vent", "cables", "bolts", "pebbles", "weeds", "hazard", "patch", "stain"], ["ac", "vent", "pipe", "box", "cable", "drip"], 0.18),
        ["shop"] = (["papers", "scuffs", "socket", "cables", "stain"], ["poster", "stickers", "lamp", "fuse", "plaque"], 0.1),
        ["bar"] = (["papers", "scuffs", "stain", "cables", "socket"], ["poster", "flyers", "lamp", "stickers", "fuse"], 0.12),
        ["apartment"] = (["papers", "scuffs", "stain", "socket"], ["poster", "torn", "lamp", "fuse", "drip"], 0.1),
        ["corp"] = (["socket", "vent", "scuffs"], ["camera", "vent", "plate", "lamp", "plaque"], 0.06),
        ["clinic"] = (["socket", "scuffs", "papers"], ["vent", "plate", "lamp", "poster"], 0.07),
        ["ruin"] = (["pebbles", "rocks", "weeds", "moss", "patch", "cables", "papers", "scuffs"], ["moss", "drip", "plate", "cable", "torn", "pipe"], 0.2),
    };

    /// <summary>
    /// The greebles for a place: seeded per tile like the decals, so a place always looks the same. Floor greebles
    /// are turned to any of 8 orientations and nudged up to a third of a tile off the grid (only over open floor);
    /// wall greebles go on walls whose face can be seen, nudged sideways only along a run of wall. Tiles in
    /// <paramref name="keepClear"/> (exits) get none.
    /// </summary>
    public static List<Greeble> Greebles(Place place, long seed, IReadOnlySet<(int X, int Y)> keepClear)
    {
        var list = new List<Greeble>();
        if (!GreebleSets.TryGetValue(place.Biome, out var set))
        {
            return list;
        }
        bool Is(int x, int y, Func<char, bool> test) => x >= 0 && y >= 0 && x < place.Width && y < place.Height && !keepClear.Contains((x, y)) && test(LocationGen.Tile(place, x, y));
        bool Floor(char c) => c is '.' or ',';
        for (var y = 0; y < place.Height; y++)
        {
            for (var x = 0; x < place.Width; x++)
            {
                if (keepClear.Contains((x, y)))
                {
                    continue;
                }
                var tile = LocationGen.Tile(place, x, y);
                var u = Seed.Unit(seed, x, y, "greeble");
                var pick = Seed.Of(seed, x, y, "greeble-pick");
                var flip = (pick >> 12) % 2 == 1;
                var dx = (float)(Seed.Unit(seed, x, y, "greeble-x") - 0.5) * 0.66f;
                if (Floor(tile) && u < set.Density)
                {
                    var dy = (float)(Seed.Unit(seed, x, y, "greeble-y") - 0.5) * 0.66f;
                    if (!Is(x + Math.Sign(dx), y, Floor))
                    {
                        dx = 0;
                    }
                    if (!Is(x, y + Math.Sign(dy), Floor))
                    {
                        dy = 0;
                    }
                    var name = set.Floor[(int)(pick % (ulong)set.Floor.Length)];
                    list.Add(new(Sheets.FloorGreeble(name), x + dx, y + dy, (pick >> 8) % 4 * 90, flip));
                }
                else if (tile == '#' && u < set.Density * 1.5 && Is(x, y + 1, c => c != '#'))
                {
                    if (!Is(x - 1, y, c => c == '#') || !Is(x + 1, y, c => c == '#'))
                    {
                        dx = 0;
                    }
                    var name = set.Wall[(int)(pick % (ulong)set.Wall.Length)];
                    list.Add(new(Sheets.WallGreeble(name), x + dx * 0.6f, y, 0, flip));
                }
            }
        }
        return list;
    }

    /// <summary>Decal frames (in decals.png) for a tile, bottom first.</summary>
    public static IEnumerable<int> Decals(long placeSeed, int x, int y, char tile, string biome, float wear)
    {
        var u = Seed.Unit(placeSeed, x, y, "decal");
        var pick = (int)(Seed.Of(placeSeed, x, y, "pick") % 64);
        if (tile is '#' or 'W')
        {
            // walls: graffiti in rough places, neon strips in nightlife, grime everywhere worn
            if (biome is "street" or "alley" or "sewer" or "ruin" && u < wear * 0.22)
            {
                yield return Sheets.Graffiti + pick % 6;
            }
            else if (biome is "street" or "bar" or "shop" && u > 0.93)
            {
                yield return Sheets.Neon + pick % 4;
            }
            if (Seed.Unit(placeSeed, x, y, "wallgrime") < wear * 0.4)
            {
                yield return Sheets.Grime + pick % 4;
            }
            yield break;
        }
        if (tile is not ('.' or ','))
        {
            yield break;
        }
        if (u < wear * 0.35)
        {
            yield return Sheets.Grime + pick % 4;
        }
        var v = Seed.Unit(placeSeed, x, y, "floor2");
        if (v < wear * 0.12)
        {
            yield return Sheets.Cracks + pick % 4;
        }
        else if (v < wear * 0.18 && biome is "street" or "alley" or "sewer" or "roof")
        {
            yield return Sheets.Puddle + pick % 2;
        }
        else if (v < wear * 0.26 && biome is not ("corp" or "clinic"))
        {
            yield return Sheets.Trash + pick % 4;
        }
        else if (v > 1 - wear * 0.04 && biome == "ruin")
        {
            yield return Sheets.Scorch + pick % 2;
        }
    }
}
