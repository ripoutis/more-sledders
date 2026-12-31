using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MoreSledders
{
    internal sealed class ChaosCheats : SleddersMod
    {
        public override string MenuTitle { get { return "Chaos"; } }
        public override int MenuOrder { get { return 25; } }

        internal Pref<float> count, spread, size, push, life;
        internal Pref<string> style, mix;
        internal Pref<bool> aim, hitsMe;
        internal Pref<float> puntPower, reach;
        internal Pref<float> shockRadius, shockPower, shockLift;
        internal Pref<bool> shockSnow;
        internal Pref<string> planet;
        internal Pref<bool> paint;
        internal Pref<float> hue, saturation, brightness;
        internal Pref<string> finish, parts;
        private Pref<string> paintSaved;
        private Pref<Key> avalancheKey, puntKey, pullKey, shockKey;
        private Pref<PadButton> avalanchePad, puntPad, pullPad, shockPad;
        private Pref<Key>[] keys;

        private ChaosAvalanche avalanche;
        private ChaosBlast blast;
        private ChaosPlanet world;
        private ChaosPaint garage;

        private readonly Dictionary<string, string> saved = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private Component modelSled;
        private string model = "";
        private float modelCheck;
        private bool loading;
        private string clash;
        private float clashCheck;

        public override void OnLoad()
        {
            count = Prefs.Slider("avalanche_count", 80f, 20f, ChaosAvalanche.Cap, "Pieces", "0");
            spread = Prefs.Slider("avalanche_width", 40f, 10f, 120f, "Width", "0", "How wide the slide is");
            size = Prefs.Slider("avalanche_size", 1f, 0.4f, 3f, "Piece size", "0.0");
            push = Prefs.Slider("avalanche_push", 10f, 0f, 40f, "Starting push", "0", "Speed each piece starts with, gravity does the rest");
            life = Prefs.Slider("avalanche_life", 30f, 5f, 120f, "Clean up after", "0", "Pieces shrink away after this long");
            style = Prefs.Choice("avalanche_style", "Slide", new[] { "Slide", "Rain" }, "Style", "Slide comes down the slope above you, Rain drops out of the sky around you");
            mix = Prefs.Choice("avalanche_mix", "Rocks and snow", new[] { "Rocks and snow", "Rocks", "Snow" }, "Made of", "Rocks and the snow that drops off trees, from the map or from the game's own props");
            aim = Prefs.Toggle("avalanche_aim", false, "Aim at me", "Every piece starts out heading for your sled");
            hitsMe = Prefs.Toggle("avalanche_hits_me", true, "Pieces hit my sled", "Off lets the slide pass through you");
            avalancheKey = Prefs.Keybind("key_avalanche", Key.None, "Start avalanche");
            avalanchePad = Prefs.PadBind("pad_avalanche", PadButton.None, "Start avalanche");

            puntPower = Prefs.Slider("punt_power", 30f, 5f, 80f, "Punt strength", "0");
            reach = Prefs.Slider("reach", 15f, 5f, 40f, "Reach", "0", "Measured from your sled");
            puntKey = Prefs.Keybind("key_punt", Key.F1, "Punt");
            pullKey = Prefs.Keybind("key_pull", Key.F2, "Pull");
            puntPad = Prefs.PadBind("pad_punt", PadButton.None, "Punt");
            pullPad = Prefs.PadBind("pad_pull", PadButton.None, "Pull");

            shockRadius = Prefs.Slider("shockwave_radius", 18f, 5f, 60f, "Radius", "0");
            shockPower = Prefs.Slider("shockwave_power", 25f, 5f, 80f, "Strength", "0", "Speed given to things right next to you, less further out");
            shockLift = Prefs.Slider("shockwave_lift", 0.35f, 0f, 1.5f, "Lift", "0.00", "How much of the push goes up");
            shockSnow = Prefs.Toggle("shockwave_snow", true, "Kick up snow", "Fires the sled's own snow spray outward. Only you see it");
            shockKey = Prefs.Keybind("key_shockwave", Key.F3, "Shockwave");
            shockPad = Prefs.PadBind("pad_shockwave", PadButton.None, "Shockwave");

            planet = Prefs.Session(Prefs.Choice("planet", "Earth", ChaosPlanet.Names, "Planet", "Gravity and air for everything in your game"));

            paint = Prefs.Toggle("paint", false, "Paint my sled", "Only you see this paint");
            hue = Prefs.Slider("paint_hue", 200f, 0f, 360f, "Hue", "0");
            saturation = Prefs.Slider("paint_saturation", 0.75f, 0f, 1f, "Saturation", "0.00");
            brightness = Prefs.Slider("paint_brightness", 0.8f, 0f, 1f, "Brightness", "0.00");
            finish = Prefs.Choice("paint_finish", "Stock", ChaosPaint.Finishes, "Finish", "Matte to gloss. Stock keeps the factory finish");
            parts = Prefs.Choice("paint_parts", "Body", ChaosPaint.Parts, "Paint", "Which parts of the sled get the colour");
            paintSaved = Prefs.Hidden("paint_saved", "");
            paintSaved.ForgottenOnReset = true;

            keys = new[] { avalancheKey, puntKey, pullKey, shockKey };
            avalanche = new ChaosAvalanche(this);
            blast = new ChaosBlast(this);
            world = new ChaosPlanet();
            garage = new ChaosPaint();

            ReadSaved(paintSaved.Value);
            paintSaved.Changed += ReadSaved;
            paint.Changed += v => SavePaint();
            hue.Changed += v => SavePaint();
            saturation.Changed += v => SavePaint();
            brightness.Changed += v => SavePaint();
            finish.Changed += v => SavePaint();
            parts.Changed += v => SavePaint();

            ConCommands.Add("avalanche", "avalanche [count]: slide of rocks and snow from the slope above you, 20 to 300. avalanche clear removes them. Only you see it", Avalanche);
            ConCommands.Add("planet", "planet [earth|moon|mars|jupiter|zerog]: gravity and air for your game. Sets chaos_planet", Planet);
            ConCommands.Add("punt", "punt: throws the loose object you aim at away from you", a => Report(blast.Punt, false));
            ConCommands.Add("pull", "pull: lobs the loose object you aim at back to you", a => Report(blast.Pull, false));
            ConCommands.Add("shockwave", "shockwave: throws every loose object around your sled outward. Riders are not pushed", a => Report(blast.Shockwave, false));
        }

        private delegate bool Act(out string message);

        private void Report(Act act, bool toast, bool quiet = false)
        {
            if (!Enabled)
            {
                if (toast) Toasts.Show("Chaos is turned off in Mods", Toasts.Kind.Error);
                else ConCommands.Warn("Chaos is turned off in Mods");
                return;
            }
            string message;
            var ok = act(out message);
            if (message == null) return;
            if (toast)
            {
                if (!ok || !quiet) Toasts.Show(message, ok ? Toasts.Kind.Info : Toasts.Kind.Error);
            }
            else if (ok) ConCommands.Print(message);
            else ConCommands.Warn(message);
        }

        private void Avalanche(string[] a)
        {
            if (a.Length > 0 && string.Equals(a[0], "clear", StringComparison.OrdinalIgnoreCase))
            {
                var n = avalanche.Clear();
                ConCommands.Print(n == 0 ? "Nothing to clear" : "Cleared " + n + " pieces");
                return;
            }
            var want = Mathf.RoundToInt(count.Value);
            int parsed;
            if (a.Length > 0)
            {
                if (!int.TryParse(a[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
                {
                    ConCommands.Warn("avalanche [count] or avalanche clear");
                    return;
                }
                want = Mathf.Clamp(parsed, 20, ChaosAvalanche.Cap);
            }
            Report((out string m) => avalanche.Start(want, out m), false);
        }

        private void Planet(string[] a)
        {
            if (a.Length == 0)
            {
                ConCommands.Print("planet = " + planet.Value + ". " + world.Readout());
                return;
            }
            var pick = ChaosPlanet.Match(string.Join(" ", a));
            if (pick == null)
            {
                ConCommands.Warn("planet " + string.Join(", ", ChaosPlanet.Names).ToLowerInvariant());
                return;
            }
            planet.Value = pick;
            ConCommands.Print("planet = " + pick + ". " + ChaosPlanet.Blurbs[ChaosPlanet.Index(pick)]);
        }

        public override void OnDisable()
        {
            avalanche.Destroy();
            blast.Reset();
            world.Restore();
            garage.Restore();
            modelSled = null;
        }

        public override void OnSceneLoaded(string scene, int index)
        {
            avalanche.Prune();
            blast.Reset();
            modelSled = null;
        }

        internal Color PaintColor
        {
            get { return Color.HSVToRGB(Mathf.Repeat(hue.Value / 360f, 1f), saturation.Value, brightness.Value); }
        }

        private void TrackModel()
        {
            var sled = Game.Sled;
            if (ReferenceEquals(sled, modelSled) && Time.unscaledTime < modelCheck) return;
            modelCheck = Time.unscaledTime + 2f;
            modelSled = sled;
            if (sled == null) return;
            var name = Game.SledAsset;
            if (name == model) return;
            model = name;
            LoadPaint();
        }

        private void LoadPaint()
        {
            string entry;
            loading = true;
            try
            {
                if (!saved.TryGetValue(model, out entry))
                {
                    paint.Value = false;
                    return;
                }
                var f = entry.Split('|');
                float h, s, v;
                if (f.Length < 6) return;
                paint.Value = f[0] == "1";
                if (float.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out h)) hue.Value = Mathf.Clamp(h, hue.Min, hue.Max);
                if (float.TryParse(f[2], NumberStyles.Float, CultureInfo.InvariantCulture, out s)) saturation.Value = Mathf.Clamp01(s);
                if (float.TryParse(f[3], NumberStyles.Float, CultureInfo.InvariantCulture, out v)) brightness.Value = Mathf.Clamp01(v);
                if (Array.IndexOf(ChaosPaint.Finishes, f[4]) >= 0) finish.Value = f[4];
                if (Array.IndexOf(ChaosPaint.Parts, f[5]) >= 0) parts.Value = f[5];
            }
            finally
            {
                loading = false;
            }
        }

        private void ReadSaved(string text)
        {
            saved.Clear();
            foreach (var entry in text.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var bar = entry.IndexOf('|');
                if (bar > 0) saved[entry.Substring(0, bar)] = entry.Substring(bar + 1);
            }
        }

        private void SavePaint()
        {
            if (loading || model.Length == 0 || paintSaved == null) return;
            saved[model] = (paint.Value ? "1" : "0") + "|" + hue.Value.ToString("0.#", CultureInfo.InvariantCulture) + "|" + saturation.Value.ToString("0.###", CultureInfo.InvariantCulture)
                + "|" + brightness.Value.ToString("0.###", CultureInfo.InvariantCulture) + "|" + finish.Value + "|" + parts.Value;
            WriteSaved();
        }

        private void ForgetPaint()
        {
            if (saved.Count == 0) return;
            saved.Clear();
            WriteSaved();
        }

        private void WriteSaved()
        {
            var sb = new StringBuilder();
            foreach (var pair in saved)
            {
                if (pair.Key.IndexOf(';') >= 0 || pair.Key.IndexOf('|') >= 0) continue;
                sb.Append(pair.Key).Append('|').Append(pair.Value).Append(';');
            }
            paintSaved.Value = sb.ToString();
        }

        public override void OnUpdate()
        {
            world.Tick(planet.Value);
            TrackModel();
            garage.Tick(paint.Value, PaintColor, Mathf.Max(0, Array.IndexOf(ChaosPaint.Finishes, finish.Value)), Mathf.Max(0, Array.IndexOf(ChaosPaint.Parts, parts.Value)));
            avalanche.Tick();
            blast.Tick();
            if (Menu.InputTaken || !Game.HasSled) return;
            if (Keys.Pressed(avalancheKey.Value) || Pad.Pressed(avalanchePad.Value)) Report((out string m) => avalanche.Start(Mathf.RoundToInt(count.Value), out m), true);
            if (Keys.Pressed(puntKey.Value) || Pad.Pressed(puntPad.Value)) Report(blast.Punt, true, true);
            if (Keys.Pressed(pullKey.Value) || Pad.Pressed(pullPad.Value)) Report(blast.Pull, true, true);
            if (Keys.Pressed(shockKey.Value) || Pad.Pressed(shockPad.Value)) Report(blast.Shockwave, true);
        }

        public override void OnHud(Hud hud)
        {
            if (planet.Value != "Earth") hud.Status(planet.Value == "Zero-G" ? "Zero-G everywhere" : planet.Value + " gravity", null);
        }

        public override void OnFixedUpdate()
        {
            avalanche.FixedTick();
        }

        private static string Bind(Pref<Key> key, Pref<PadButton> pad)
        {
            if (Pad.Active && pad.Value != PadButton.None) return Pad.Name(pad.Value);
            return key.Value == Key.None ? "no key" : Keys.Name(key.Value);
        }

        private string Clashes()
        {
            if (Time.unscaledTime < clashCheck) return clash;
            clashCheck = Time.unscaledTime + 1f;
            StringBuilder sb = null;
            foreach (var group in Prefs.All)
            {
                if (group == Prefs) continue;
                foreach (var item in group.Items)
                {
                    var other = item as Pref<Key>;
                    if (other == null || other.Value == Key.None) continue;
                    foreach (var mine in keys)
                    {
                        if (mine.Value != other.Value) continue;
                        if (sb == null) sb = new StringBuilder();
                        else sb.Append(' ');
                        sb.Append(Keys.Name(mine.Value)).Append(" is also ").Append(other.Label.ToLowerInvariant()).Append(" in ").Append(group.Name).Append('.');
                    }
                }
            }
            clash = sb == null ? null : sb.ToString();
            return clash;
        }

        public override void OnMenu(Page p)
        {
            p.Note("Rocks, punts, shockwaves, snow clouds and paint only happen on your screen. Your own sled is the exception: other riders see it get hit, float or drift.");
            var keyClash = Clashes();
            if (keyClash != null) p.Note(keyClash, true);

            if (!avalanche.Scanned && Game.HasSled && !p.Searching && p.Shows("Avalanche")) avalanche.Scan();
            p.Section("Avalanche", avalanche.Live > 0 ? avalanche.Live + " pieces out" : null);
            if (!Game.HasSled) p.Note("Load into a map to start one.");
            else if (avalanche.Loading) p.Note("Loading rocks and snow.");
            else if (avalanche.Scanned && !avalanche.Available) p.Note("This version of the game has no rocks or snow the avalanche can use.", true);
            if (avalanche.Available || p.Searching || p.Invoking)
            {
                var go = p.ButtonGrid(2, new[] { "Start avalanche", "Clear" }, new[] { Bind(avalancheKey, avalanchePad), null });
                if (go == 0) Report((out string m) => avalanche.Start(Mathf.RoundToInt(count.Value), out m), true);
                else if (go == 1 && avalanche.Clear() == 0) Toasts.Show("Nothing to clear");
                p.Choice(style);
                p.Choice(mix);
                p.Slider(count);
                p.Slider(spread, " m");
                p.Slider(size, "x");
                p.Slider(push, " m/s");
                p.Toggle(aim);
                p.Toggle(hitsMe);
                p.Slider(life, " s");
                p.Keybind(avalancheKey);
                p.PadBind(avalanchePad);
            }

            p.Section("Gravity gun");
            p.Note("Aim at anything loose: your props, avalanche pieces, game objects that can already move. Punt throws it away, pull lobs it back to you. Sleds and riders are never touched.");
            var gun = p.ButtonGrid(2, new[] { "Punt", "Pull" }, new[] { Bind(puntKey, puntPad), Bind(pullKey, pullPad) });
            if (gun == 0) Report(blast.Punt, true, true);
            else if (gun == 1) Report(blast.Pull, true, true);
            p.Slider(puntPower, " m/s");
            p.Slider(reach, " m");
            p.Keybind(puntKey);
            p.Keybind(pullKey);
            p.PadBind(puntPad);
            p.PadBind(pullPad);

            p.Section("Shockwave");
            p.Note("Throws every loose object around your sled outward, hardest right next to you. Riders are not pushed.");
            if (p.Button("Shockwave", ButtonKind.Normal, Bind(shockKey, shockPad))) Report(blast.Shockwave, true);
            p.Slider(shockRadius, " m");
            p.Slider(shockPower, " m/s");
            p.Slider(shockLift);
            p.Toggle(shockSnow);
            if (shockSnow.Value && blast.SnowSource != null) p.Note("Snow comes from " + blast.SnowSource + ".");
            p.Keybind(shockKey);
            p.PadBind(shockPad);

            p.Section("Planet", planet.Value == "Earth" ? null : planet.Value);
            p.Choice(planet);
            p.Note(ChaosPlanet.Blurbs[ChaosPlanet.Index(planet.Value)] + " " + world.Readout());
            p.Note("Changes gravity for everything in your game, props and loose objects included. The gravity slider in Sled multiplies whatever the planet sets. Earth puts the game's own values back.");

            p.Section("Garage paint", Game.HasSled ? Game.SledName : null);
            p.Toggle(paint);
            var chip = p.Custom(26);
            if (chip.y > -10000f && Draw.Repaint) Draw.Sunken(chip, PaintColor);
            p.Slider(hue, "°");
            p.Slider(saturation);
            p.Slider(brightness);
            p.Choice(finish);
            p.Choice(parts);
            if (!Game.HasSled) p.Note("Get on a sled to paint it. Each sled model keeps its own paint.");
            else if (paint.Value && garage.Count == 0) p.Note("Nothing on this sled takes paint.", true);
            else
            {
                var line = "Saved for this sled model. Only you see this paint.";
                if (paint.Value && !garage.UsesWrap) line = "This sled has no wrap colours, so the paint tints its texture instead. " + line;
                if (paint.Value && finish.Value != "Stock" && !garage.HasGloss) line = "This paint has no gloss setting, so the finish does nothing here. " + line;
                p.Note(line);
            }
            if (saved.Count > 0 && p.Button("Stock paint on every sled", ButtonKind.Quiet))
            {
                loading = true;
                paint.Value = false;
                loading = false;
                ForgetPaint();
                Toasts.Show("Paint cleared on every sled");
            }
        }
    }
}
