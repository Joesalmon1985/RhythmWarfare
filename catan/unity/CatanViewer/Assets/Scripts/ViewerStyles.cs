using UnityEngine;

/// <summary>IMGUI styles scaled to the window height, plus small drawing helpers shared by the panels.</summary>
public sealed class ViewerStyles
{
    public GUIStyle Box, Label, Bold, Small, Number, RedNumber, Tiny, Title, Pips, Harbour, TinyText;

    /// <summary>UI scale (1 at 1000 px high). Stays 1 until the first Ensure().</summary>
    public float Ui { get; private set; } = 1f;

    private readonly Texture2D _white;

    public ViewerStyles()
    {
        _white = new Texture2D(1, 1);
        _white.SetPixel(0, 0, Color.white);
        _white.Apply();
    }

    /// <summary>Builds the styles, again whenever the window height changes the scale. Call from OnGUI.</summary>
    public void Ensure()
    {
        float ui = Mathf.Clamp(Screen.height / 1000f, 0.7f, 2.5f);
        if (Box != null && Mathf.Approximately(ui, Ui)) return;
        Ui = ui;
        int F(float px) => Mathf.RoundToInt(px * Ui);
        Box = new GUIStyle(GUI.skin.box) { padding = new RectOffset(F(8), F(8), F(6), F(6)), alignment = TextAnchor.UpperLeft };
        Label = new GUIStyle(GUI.skin.label) { fontSize = F(15), wordWrap = true, richText = true };
        Bold = new GUIStyle(Label) { fontStyle = FontStyle.Bold, fontSize = F(17) };
        Title = new GUIStyle(Label) { fontStyle = FontStyle.Bold, fontSize = F(20) };
        Small = new GUIStyle(Label) { fontSize = F(13) };
        Tiny = new GUIStyle(Label) { fontSize = F(12), alignment = TextAnchor.MiddleCenter, wordWrap = false };
        Tiny.normal.textColor = Color.white;
        TinyText = new GUIStyle(Small) { fontSize = F(12) };
        Pips = new GUIStyle(Tiny) { fontSize = F(13) };
        Pips.normal.textColor = new Color(0.1f, 0.1f, 0.1f);
        Harbour = new GUIStyle(Tiny) { fontStyle = FontStyle.Bold, fontSize = F(13) };
        Number = new GUIStyle(Label) { fontSize = F(26), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = false };
        Number.normal.textColor = new Color(0.1f, 0.1f, 0.1f);
        RedNumber = new GUIStyle(Number);
        RedNumber.normal.textColor = new Color(0.8f, 0.05f, 0.05f);
        GUI.skin.button.fontSize = F(14);
        GUI.skin.textField.fontSize = F(14);
    }

    /// <summary>A filled rectangle.</summary>
    public void Swatch(Rect r, Color c)
    {
        var old = GUI.color; GUI.color = c; GUI.DrawTexture(r, _white); GUI.color = old;
    }

    /// <summary>The dark side-panel background.</summary>
    public void Background(Rect r) => Swatch(r, new Color(0.12f, 0.12f, 0.14f, 0.96f));
}
