using Catan.Runner;
using UnityEngine;

/// <summary>
/// The viewer's MonoBehaviour: sets up the camera, runs the frame loop and lays out the panels.
/// All rules and state live in the engine (Catan.Engine.dll). ViewerController only calls
/// PlaybackSession.Step() / ApplyHuman(), and everything else here only reads state to draw it.
/// </summary>
public sealed class CatanViewer : MonoBehaviour
{
    private readonly ViewerController _ctl = new ViewerController();
    private readonly InfoPanel _info = new InfoPanel();
    private readonly AdvicePanel _advice = new AdvicePanel();
    private ViewerStyles _styles;
    private BoardRenderer _board;
    private SelfTest _selfTest;
    private Camera _cam;

    private PlaybackSession Session => _ctl.Session;

    private void Start()
    {
        _cam = Camera.main;
        if (_cam == null) { var go = new GameObject("Main Camera"); go.tag = "MainCamera"; _cam = go.AddComponent<Camera>(); }
        _cam.orthographic = true;
        _cam.transform.SetPositionAndRotation(new Vector3(0, 30, 0), Quaternion.Euler(90, 0, 0));
        _cam.clearFlags = CameraClearFlags.SolidColor;
        _cam.backgroundColor = new Color(0.18f, 0.42f, 0.66f);   // sea
        _cam.nearClipPlane = 0.1f; _cam.farClipPlane = 100f;
        _styles = new ViewerStyles();
        Application.targetFrameRate = 60;
        _ctl.SessionStarted += OnSessionStarted;
        _selfTest = SelfTest.FromCommandLine(_ctl);
        _ctl.NewGame(newSeed: true);
    }

    private void OnSessionStarted(PlaybackSession s)
    {
        _board?.Destroy();
        _board = new BoardRenderer(s.Game);
        _info.Reset();
    }

    private void Update()
    {
        if (Session == null) return;
        _ctl.BeginFrame();
        _selfTest?.Tick(_ctl);
        _ctl.Advance(Time.deltaTime);
        _board.Sync();
        if (Session.HumanSeat >= 0) _ctl.Human.Refresh(Session);
        FitCamera();
    }

    // ---------------------------------------------------------------- layout

    private float Ui => _styles?.Ui ?? 1f;
    private float LeftW => 360 * Ui;
    private float RightW => 400 * Ui;
    private float HumanH => Session != null && Session.HumanSeat >= 0 ? 200 * Ui : 0;
    private float AdviceH => Session != null && Session.HasAdvisor ? 150 * Ui : 0;

    private void FitCamera()
    {
        float w = Mathf.Max(100, Screen.width - LeftW - RightW);
        float h = Mathf.Max(100, Screen.height - HumanH - AdviceH);
        _cam.pixelRect = new Rect(LeftW, HumanH, w, h);
        Vector2 half = _board.HalfExtents;
        float aspect = w / h;
        _cam.orthographicSize = Mathf.Max(half.y, half.x / aspect) * 1.03f;
    }

    // ---------------------------------------------------------------- GUI

    private void OnGUI()
    {
        if (Session == null) return;
        var st = _styles;
        st.Ensure();
        _board.DrawLabels(_cam, st.Number, st.RedNumber, st.Pips, st.Harbour);
        if (Session.HumanSeat >= 0)
        {
            _ctl.Human.DrawBoardSpots(Session, _board, _cam, st.Ui);
            var r = new Rect(LeftW, Screen.height - HumanH, Screen.width - LeftW - RightW, HumanH);
            st.Swatch(r, Session.IsHumanTurn ? new Color(1f, 0.92f, 0.3f) : new Color(0.3f, 0.3f, 0.33f));
            st.Swatch(new Rect(r.x + 3, r.y + 3, r.width - 6, r.height - 6), new Color(0.12f, 0.12f, 0.14f, 0.97f));
            _ctl.Human.DrawPanel(new Rect(r.x + 10, r.y + 6, r.width - 20, r.height - 12), Session, st.Label, st.Bold, st.Small, st.Ui);
        }
        if (Session.HasAdvisor) _advice.Draw(new Rect(LeftW, 0, Screen.width - LeftW - RightW, AdviceH), Session, _ctl.Human, _board, _cam, st);

        st.Background(new Rect(0, 0, LeftW, Screen.height));
        st.Background(new Rect(Screen.width - RightW, 0, RightW, Screen.height));
        PlayersPanel.Draw(new Rect(4, 4, LeftW - 8, Screen.height - 8), Session, st);
        _info.Draw(new Rect(Screen.width - RightW + 4, 4, RightW - 8, Screen.height - 8), _ctl, st, () => _board.Sync());
    }
}
