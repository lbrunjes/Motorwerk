using Motorwerk;

namespace Inheritance;

/// <summary>
/// Inheritance: a high-cyberpunk RPG. The heir to a destroyed corporate empire survives the crash and takes revenge.
/// Saves are plain JSON through engine.Saves; the game runs in the engine's sandbox.
/// </summary>
public sealed class InheritanceGame : IGame
{
    public string Name => "Inheritance";

    public void Init(Engine engine)
    {
        Session.Engine = engine;
        Session.Tuning = engine.Settings.Get("tuning", new Tuning());
        Book.Current = Book.From(
            engine.Assets.Json<RulesFile>("data/rules.json"),
            engine.Assets.Json<SkillFile>("data/skills.json"),
            engine.Assets.Json<TraitFile>("data/traits.json"),
            engine.Assets.Json<ItemFile>("data/items.json"),
            engine.Assets.Json<TextFile>("data/text.json"));

        engine.Actions.Bind("left", "A", "Left", "Pad.DPadLeft", "Pad.LeftX-");
        engine.Actions.Bind("right", "D", "Right", "Pad.DPadRight", "Pad.LeftX+");
        engine.Actions.Bind("up", "W", "Up", "Pad.DPadUp", "Pad.LeftY-");
        engine.Actions.Bind("down", "S", "Down", "Pad.DPadDown", "Pad.LeftY+");
        engine.Actions.Bind("interact", "E", "Pad.South");
        engine.Actions.Bind("attack", "F", "Pad.West");
        engine.Actions.Bind("target", "Tab", "Pad.RightShoulder");
        engine.Actions.Bind("pause", "Space", "Pad.Start");
        engine.Actions.Bind("menu", "Escape", "Pad.Back");
        engine.Actions.Bind("inventory", "I", "Pad.North");
        engine.Actions.Bind("journal", "J", "Pad.LeftShoulder");
        engine.Actions.Bind("rotate", "R", "Pad.RightStick");
        engine.Actions.Bind("use", "U", "Pad.LeftStick");
        engine.Actions.Bind("inspect", "Q");
        engine.Actions.Bind("haggle", "H");
        engine.Actions.Bind("drop", "X");

        engine.Scenes.Register("title", () => new TitleScene());
        engine.Scenes.Register("create", () => new CreateScene());
        engine.Scenes.Register("cutscene", () => new CutsceneScene());
        engine.Scenes.Register("explore", () => new ExploreScene());
        engine.Scenes.Register("orders", () => new OrdersScene());
        engine.Scenes.Register("talk", () => new TalkScene());
        engine.Scenes.Register("inventory", () => new InventoryScene());
        engine.Scenes.Register("journal", () => new JournalScene());
        engine.Scenes.Register("menu", () => new MenuScene());
        engine.Scenes.Register("end", () => new EndScene());
        var scene = engine.Settings.Get("devScene", "title");
        if (scene != "title")
        {
            Developer(engine, scene);
        }
        if (scene.StartsWith("ending-") || scene == "death")
        {
            engine.Scenes.Switch("cutscene");
            return;
        }
        if (scene is "inventory" or "journal" or "orders" or "talk" or "menu")
        {
            engine.Scenes.Switch("explore");
            engine.Scenes.Push(scene);
            return;
        }
        engine.Scenes.Switch(scene);
    }

    /// <summary>
    /// For headless checks (the "devScene" setting: create|cutscene|explore|inventory|journal|talk|orders|menu|end,
    /// or an ending cutscene: ending-blood|ending-ruin|ending-exposure|death):
    /// starts a throwaway "dev" save with a default heir so any screen can be opened directly.
    /// </summary>
    static void Developer(Engine engine, string scene)
    {
        var s = Session.NewSave("dev");
        if (scene == "create")
        {
            return;
        }
        var sheet = new Sheet()
            .WithStat("reflex", 50)
            .WithStat("mind", 45)
            .WithTrait("vow_revenge", 1)
            .WithTrait("wealth", 1)
            .WithSkill("guns_pistol", 3)
            .WithSkill("brawling", 2);
        var hero = new Hero("Ash Halloran", sheet, new Look(1, 0, 0, 0, 1, 0, 0), ["pistol", "suit", "medkit", "knife"]);
        Setup.Begin(s, hero, 12345, Session.Tuning);
        if (scene == "cutscene")
        {
            return;
        }
        Setup.Start(s);
        if (scene == "talk")
        {
            Session.TalkTo = s.Db.Things.First(t => t.Name == "Mother").Id;
        }
        if (scene.StartsWith("ending-"))
        {
            // a finished final stage of the chosen route, as if the heir had just won
            var vector = scene["ending-".Length..];
            s.Add(new Quest
            {
                Title = "dev",
                Vector = vector,
                Stage = Revenge.Stages,
                State = "done",
            });
            s.Put(s.Game with { Phase = "won" });
            Session.EndText = Revenge.Ending(vector, s.NameOf(s.Game.AttackerCorpId));
        }
        if (scene == "death")
        {
            s.Put(s.Game with { Phase = "dead" });
            Session.EndText = "dev death";
        }
        if (scene == "end")
        {
            Session.EndText = "Vanta Dynamics' board resigns in disgrace as the leaks spread across every feed in the city.";
        }
    }
}
