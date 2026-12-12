// Synthesizes the platformer's sound effects and writes them as 44.1 kHz 16-bit mono WAVs into assets/sfx/.
// A port of the web version's Web Audio sounds: oscillators with exponential pitch and volume ramps,
// RBJ biquad filters (the same ones Web Audio uses), noise and vibrato. The output is the same every run.
//
//   dotnet run --project games/platformer/tools/SfxBaker [output folder]

using Platformer.SfxBaker;

var outDir = args.Length > 0 ? args[0] : Path.Combine(Synth.FindGame(), "assets", "sfx");
Directory.CreateDirectory(outDir);
var count = 0;
foreach (var (name, clip) in Sounds.All())
{
    Wav.Write(Path.Combine(outDir, name + ".wav"), clip);
    count++;
}
Console.WriteLine($"Wrote {count} sounds to {outDir}");
