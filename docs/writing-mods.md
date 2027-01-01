# Writing mods

Put a `.dll` in `Sledders/MoreSledders/Mods`. It loads and hot reloads without restarting the game. Start from my example, `MoreSledders/ExampleMod/ExampleMod.cs`.

```csharp
[ModInfo("My Mod", "1.0.0", "me")]
public sealed class MyMod : SleddersMod
{
    private Pref<bool> on;

    public override string MenuTitle => "My Mod";

    public override void OnLoad()
    {
        on = Prefs.Toggle("on", true, "Do the thing");
        ConCommands.Add("mymod_hello", "mymod_hello: says hi", args => ConCommands.Print("hi " + string.Join(" ", args)));
    }

    public override void OnUpdate()
    {
        if (Menu.InputTaken) return;
    }

    public override void OnMenu(Page page)
    {
        page.Section("Main");
        page.Toggle(on);
    }
}
```

- Mods get `Log`, `Prefs` and `Harmony`. Every pref is a cvar (`my_mod_on` here) and gets the reset row and "Reset this page" for free.
- `ConCommands.Add(name, help, run)` adds a console command, and `ConCommands.Run(line)` runs a line like the console would. The args you get leave out the command name. A mod can't replace a built-in command, and its commands go away when it unloads.
- Build the tab with the `Page` calls (`Section`, `Toggle`, `Slider`, `Button`, `Buttons`, `ButtonGrid`, `Item`, `TextField`, `Keybind`, `Choice`, `Stat`, `Note`, `Pref`, `Custom`) and it gets the menu's look, pad navigation, search and pinning.
- Skip your hotkeys while `Menu.InputTaken` is true, and draw your HUD in `OnHud`. It is only called while you ride with the HUD on, and `hud.Readout`, `hud.Status` and `hud.Panel` keep clear of the game's minimap, gauges and prompts.
- Classes marked `[HarmonyPatch]` are patched on enable and unpatched on disable. A mod that keeps throwing gets turned off without taking the others down.
