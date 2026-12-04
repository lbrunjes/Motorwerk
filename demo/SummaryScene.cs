using Motorwerk;

namespace Demo;

/// <summary>A player's result for the summary screen.</summary>
record RoundResult(int Index, string Name, int Score);

/// <summary>End of round: everyone's score, best first, and an Okay button back to the title.</summary>
sealed class SummaryScene(IReadOnlyList<RoundResult> results, bool newHighScore) : Scene
{
    public override void Enter(Engine engine)
    {
        Background = Color.Hex("#14213d");
        var center = engine.ScreenSize.X / 2;

        void Centered(string text, float y, Color color, float size) =>
            World.Create(new Transform(new(center - engine.Renderer.MeasureText(text, size).X / 2, y)), new Label(text, color, size));

        Centered("Round over!", 80, Color.Gold, 56);
        if (newHighScore) Centered("New high score!", 160, Color.White, 24);

        var ranked = results.OrderByDescending(r => r.Score).ThenBy(r => r.Index).ToList();
        for (var i = 0; i < ranked.Count; i++)
        {
            var (index, name, score) = ranked[i];
            var place = ranked.FindIndex(r => r.Score == score) + 1; // ties share a place
            var y = 220 + i * 44;
            World.Create(new Transform(new(center - 220, y)), new Label($"{place}.", Color.Gray, 28));
            World.Create(new Transform(new(center - 170, y)), new Label(name, PlayScene.PlayerColors[index], 28));
            var points = $"{score} coin{(score == 1 ? "" : "s")}";
            World.Create(new Transform(new(center + 220 - engine.Renderer.MeasureText(points, 28).X, y)), new Label(points, Color.White, 28));
        }

        var okay = World.Create(new Transform(new(center - 120, 620)), new Button("Okay", new(240, 52), e => e.Scenes.Switch("title")));
        World.Res<UiState>().Focused = okay;
        Updates.Add((w, f) => { if (f.Engine.Actions.PressedByAnyone("back")) f.Engine.Scenes.Switch("title"); });
    }
}
