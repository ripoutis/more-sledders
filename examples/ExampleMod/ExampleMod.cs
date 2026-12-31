using MoreSledders;
using UnityEngine;
using UnityEngine.InputSystem;

[ModInfo("Speedometer", "1.0.0", "you", Description = "Example mod: a speed and altitude readout")]
public sealed class Speedometer : SleddersMod
{
    private Pref<bool> show;
    private Pref<bool> kmh;
    private Pref<Key> toggleKey;
    private float top;

    public override string MenuTitle { get { return "Speedometer"; } }

    public override void OnLoad()
    {
        show = Prefs.Toggle("show", true, "Show readout");
        kmh = Prefs.Toggle("kmh", true, "Use km/h", "Off shows mph");
        toggleKey = Prefs.Keybind("key", Key.None, "Show or hide");
        ConCommands.Add("speedo_top", "speedo_top [reset]: prints the top speed of this ride, reset clears it", args =>
        {
            if (args.Length > 0 && args[0] == "reset")
            {
                top = 0f;
                ConCommands.Print("Top speed cleared");
                return;
            }
            ConCommands.Print("Top speed " + TopText);
        });
        Log.Info("Speedometer loaded");
    }

    private string TopText
    {
        get { return Mathf.RoundToInt(top * (kmh.Value ? 3.6f : 2.237f)) + (kmh.Value ? " km/h" : " mph"); }
    }

    public override void OnUpdate()
    {
        if (!Menu.InputTaken && Keys.Pressed(toggleKey.Value)) show.Value = !show.Value;
        var body = Game.Body;
        if (body != null) top = Mathf.Max(top, body.linearVelocity.magnitude);
    }

    public override void OnGUI()
    {
        if (!show.Value || Menu.IsOpen || Toasts.Muted) return;
        var body = Game.Body;
        if (body == null) return;
        var factor = kmh.Value ? 3.6f : 2.237f;
        var speed = Mathf.RoundToInt(body.linearVelocity.magnitude * factor);
        var r = new Rect(Draw.S(24), Screen.height - Draw.S(96), Draw.S(170), Draw.S(70));
        Draw.Box(r, Theme.Fade(Theme.Window, 0.85f), Draw.S(12));
        Draw.Text(new Rect(r.x + Draw.S(16), r.y + Draw.S(8), r.width, Draw.S(36)), speed.ToString(), 30, Theme.Text, Anchor.Left, true);
        Draw.Text(new Rect(r.x + Draw.S(16), r.y + Draw.S(42), r.width, Draw.S(18)), (kmh.Value ? "km/h" : "mph") + "   alt " + Mathf.RoundToInt(body.position.y) + " m", 12.5f, Theme.Muted);
    }

    public override void OnMenu(Page page)
    {
        page.Section("Readout");
        page.Toggle(show);
        page.Toggle(kmh);
        page.Keybind(toggleKey);
        page.Section("This ride");
        page.Stat("Top speed", TopText);
        if (page.Button("Reset top speed")) top = 0f;
    }
}
