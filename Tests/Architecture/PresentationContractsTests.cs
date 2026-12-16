using System;
using System.Reflection;
using GoosingGeese.Garage;
using GoosingGeese.Levels;
using GoosingGeese.Presentation;
using GoosingGeese.Racing;
using GoosingGeese.Settings;
using UnityEngine;
using UnityEngine.UI;

public static class PresentationContractsTests
{
    public static string Main()
    {
        const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var race = UnityEngine.Object.FindFirstObjectByType<RaceController>();
        var screens = race.GetComponent<GameScreens>();
        var world = race.GetComponent<WorldPresentation>();
        var level = race.GetComponent<Level>();
        var definition = level.CurrentDefinition;
        string profile = race.Progress.ToJson();

        try
        {
            CheckBackgroundAudio(race.GetComponent<GameAudio>());
            var label = (Text)typeof(GameScreens).GetField("_garageLabel", Flags).GetValue(screens);
            var title = (Text)typeof(GameScreens).GetField("_menuTitle", Flags).GetValue(screens);
            string before = label.text;
            string initialTitle = race.Progress.UseEnglish ? "Goosing geese" : "Гусение гусей";
            string toggledTitle = race.Progress.UseEnglish ? "Гусение гусей" : "Goosing geese";
            Require(title.text == initialTitle, "The start screen must show the localized game title.");
            race.Progress.ToggleLanguage();
            Require(label.text != before, "Language change must refresh existing labels through model notification.");
            Require(title.text == toggledTitle, "The start screen title must refresh immediately.");
            race.Progress.ToggleLanguage();
            Require(label.text == before, "Language toggle must be reversible.");
            Require(title.text == initialTitle, "The title language toggle must be reversible.");
            var garage = race.GetComponent<RacerGarage>();
            var player = (Racer)typeof(WorldPresentation).GetField("_player", Flags).GetValue(world);
            var appearance = player.GetComponent<RacerAppearance>();
            int appearanceUpdates = 0;
            Action observeAppearance = () => appearanceUpdates++;
            appearance.AppearanceChanged += observeAppearance;

            try
            {
                world.enabled = false;
                Require(garage.Browse((garage.SelectedIndex + 1) % garage.AppearanceCount), "Preview must change while presentation is disabled.");
                world.enabled = true;
                Require(appearanceUpdates == 1, "Re-enabling presentation must synchronize the missed appearance selection.");
            }
            finally
            {
                world.enabled = true;
                garage.EndPreview();
                appearance.AppearanceChanged -= observeAppearance;
            }

            world.enabled = false;
            level.CreateLevel(unchecked(level.Seed + 1));
            world.enabled = true;
            object builder = typeof(WorldPresentation).GetField("_builder", Flags).GetValue(world);
            var root = (GameObject)typeof(SceneryBuilder).GetField("_root", Flags).GetValue(builder);
            Require(root != null && root.activeSelf, "Re-enabled world must rebuild the current level.");
            race.Progress.NextScenery(3);
            var changedRoot = (GameObject)typeof(SceneryBuilder).GetField("_root", Flags).GetValue(builder);
            Require(changedRoot != root && changedRoot.activeSelf, "Scenery must observe the model without a UI rebuild command.");
            Require(typeof(WorldPresentation).GetField("_path", Flags).GetValue(world) != null, "World must synchronize its current path.");
            var themedVehicles = new System.Collections.Generic.HashSet<GameObject>();

            for (int theme = 0; theme < 3; theme++)
            {
                level.CreateLevel(definition.Seed);
                Require(level.CurrentDefinition.Opponent.Vehicle != null
                    && themedVehicles.Add(level.CurrentDefinition.Opponent.Vehicle),
                    "Each scenery must use its own opponent vehicle.");
                race.Progress.NextScenery(3);
            }

            int selectedScenery = race.Progress.SelectedSceneryIndex;
            race.Progress.RestoreJson(race.Progress.ToJson(), Resources.Load<RacerAppearanceCatalog>("RacerAppearanceCatalog"));
            Require(race.Progress.SelectedSceneryIndex == selectedScenery, "Scenery selection must survive save and reload.");
            return "PASS: background audio; reversible localization; late world path recovery; three scenery-specific rival pools and theme persistence.";
        }
        finally
        {
            world.enabled = true;
            race.Progress.RestoreJson(profile, Resources.Load<RacerAppearanceCatalog>("RacerAppearanceCatalog"));
            level.TryRestoreLevel(definition, out _);
        }
    }

    private static void CheckBackgroundAudio(GameAudio audio)
    {
        const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var focus = typeof(GameAudio).GetMethod("OnApplicationFocus", Flags);
        var pause = typeof(GameAudio).GetMethod("OnApplicationPause", Flags);
        var music = (AudioSource)typeof(GameAudio).GetField("_music", Flags).GetValue(audio);
        var effects = (AudioSource)typeof(GameAudio).GetField("_effects", Flags).GetValue(audio);
        var engine = (AudioSource)typeof(GameAudio).GetField("_engine", Flags).GetValue(audio);
        bool hadFocus = (bool)typeof(GameAudio).GetField("_hasFocus", Flags).GetValue(audio);
        bool wasPaused = (bool)typeof(GameAudio).GetField("_applicationPaused", Flags).GetValue(audio);

        try
        {
            pause.Invoke(audio, new object[] { false });
            focus.Invoke(audio, new object[] { false });
            Require(music.mute && effects.mute && engine.mute, "Losing focus must silence the menu and race audio.");
            pause.Invoke(audio, new object[] { true });
            focus.Invoke(audio, new object[] { true });
            Require(music.mute && effects.mute && engine.mute, "Regaining focus must not resume audio while the application is paused.");
            pause.Invoke(audio, new object[] { false });
            Require(music.mute == false && effects.mute == false && engine.mute == false, "Audio must resume after focus and pause have both cleared.");
        }
        finally
        {
            focus.Invoke(audio, new object[] { hadFocus });
            pause.Invoke(audio, new object[] { wasPaused });
        }
    }

    private static void Require(bool condition, string message)
    {
        if (condition == false)
            throw new Exception(message);
    }
}
