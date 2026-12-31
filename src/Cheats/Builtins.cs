namespace MoreSledders
{
    internal static class Builtins
    {
        internal static void Register()
        {
            ModLoader.AddBuiltin(new TeleportCheats(), "Teleport", "Players, map cursor, markers, places and saved spots");
            ModLoader.AddBuiltin(new ServerCheats(), "Server", "Session info, riders, kicks, chat, rules for everyone and a join log");
            ModLoader.AddBuiltin(new SledCheats(), "Sled", "Speed, handling, fly, fuel and crash tweaks for your sled");
            ModLoader.AddBuiltin(new FunCheats(), "Fun", "Yeets, flips, rewind, bumper cars, sticking to riders, stunt tracker and slow motion");
            ModLoader.AddBuiltin(new RideCheats(), "Ride", "Ghost races against your best run, photo mode and trick combos");
            ModLoader.AddBuiltin(new CameraCheats(), "Camera", "Freecam, spectating riders, orbit shots and a clean HUD toggle");
            ModLoader.AddBuiltin(new WorldCheats(), "World", "Time, weather, map reveal and fast travel");
            ModLoader.AddBuiltin(new SandboxCheats(), "Sandbox", "Spawn the map's own props, physgun, remover, undo and duplicator");
            ModLoader.AddBuiltin(new ChaosCheats(), "Chaos", "Avalanches, gravity gun, shockwave, planet gravity and garage paint");
            ModLoader.AddBuiltin(new VisualCheats(), "Visuals", "Custom skies, field of view, effects and color");
            ModLoader.AddBuiltin(new PerfCheats(), "Performance", "Resolution scale with FSR, shadows, detail and frame rate");
            ModLoader.AddBuiltin(new DevTools(), "Developer", "Position readout, frame stats, entity inspector, collider view and console commands");
        }
    }
}
