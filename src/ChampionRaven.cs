// PotatoFighter - the champions' raven (1.2.0, test-c69). The user, 2026-11-26: "can you make one of the ravens land and
// explain the champions and cohort?"; the word, after my recommendation: "nice, warband it is". Spec:
// docs/claude/potatofighter-raven-spec.md.
// The game's own way (Tutorial, Raven and Player, decompiled 2026-11-26): a Tutorial.TutorialText added to
// Tutorial.instance.m_texts and asked for with Player.ShowTutorial. Hugin then lands 10-15 m away once no monster is near
// and no raid is on, and talks when you walk up; the game saves it as seen in your character (so it comes once) and puts
// the text in your Compendium under its label. Players who turned tutorials off in the game's settings don't get it.
// Asked for the first time you're warned of a champion (ChampionFx.Warn), so it lands once that fight is over.
namespace PotatoFighter
{
    internal static class ChampionRaven
    {
        internal const string Key = "potato_champions";   // saved in the character as seen: never rename
        private const string Topic = "Champions";
        // test-c70 (the user: "reword this, too much. "primal powers" or something", then "Build A"); 80 words until then.
        private const string Text =
            "Some beasts rise above their kin. A champion bears a name, a crown of stars and a primal power in its every blow. " +
            "A warband marches at its back. Fell the champion and they scatter. When it dies, stand clear: its power breaks loose.";

        internal static void Ask()
        {
            var player = Player.m_localPlayer;
            if (!player || !Tutorial.instance || player.HaveSeenTutorial(Key)) return;
            var texts = Tutorial.instance.m_texts;
            if (!texts.Exists(t => t != null && t.m_name == Key))
                texts.Add(new Tutorial.TutorialText { m_name = Key, m_topic = Topic, m_label = Topic, m_text = Text });
            player.ShowTutorial(Key);
            if (Creatures.Diagnostics) Plugin.Log.LogInfo("[Champion] raven asked for: Hugin lands once no monster is near and no raid is on");
        }
    }

}
