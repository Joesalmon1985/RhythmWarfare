using Catan.Runner;
using UnityEngine;

/// <summary>
/// The viewer's MonoBehaviour: sets up the camera, runs the frame loop and lays out the screens.
/// It opens on the start screen, which chooses Table mode (play one seat) or Lab mode (watch and study).
/// All rules and state live in the engine (Catan.Engine.dll). ViewerController only calls
/// PlaybackSession.Step() / ApplyHuman(); everything drawn comes from the session's GameView, which in Table
/// mode holds only what the person's seat may know.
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
    private bool Table => _ctl.Mode == ViewerMode.Table;

    private void Start()
    {
        _cam = Camera.main;
        if (_cam == null) { var go = new GameObject("Main Camera"); go.tag = "MainCamera"; _cam = go.AddComponent<Camera>(); }
        _cam.orthographic = true;
        _cam.cullingMask = ~0;   // the Outbreak viewer turns it off
        _cam.transform.SetPositionAndRotation(new Vector3(0, 30, 0), Quaternion.Euler(90, 0, 0));
        _cam.clearFlags = CameraClearFlags.SolidColor;
        _cam.backgroundColor = new Color(0.18f, 0.42f, 0.66f);   // sea
        _cam.nearClipPlane = 0.1f; _cam.farClipPlane = 100f;
        _styles = new ViewerStyles();
        Application.targetFrameRate = 60;
        _ctl.SessionChanged += OnSessionChanged;
        _selfTest = SelfTest.FromCommandLine(_ctl);
    }

    private void OnDestroy() => _board?.Destroy();

    private void OnSessionChanged(PlaybackSession s)
    {
        _board?.Destroy();
        _board = s != null ? new BoardRenderer(s.View()) : null;
        _cam.pixelRect = new Rect(0, 0, Screen.width, Screen.height);
        _info.Reset();
    }

    private void Update()
    {
        _ctl.BeginFrame();
        _selfTest?.Tick(_ctl);
        if (Session == null) return;
        _ctl.Advance(Time.deltaTime);
        if (Session == null) return;
        var view = Session.View();
        _board.Sync(view);
        if (Session.HumanSeat >= 0) _ctl.Human.Refresh(Session, view);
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
        var st = _styles;
        if (st == null) return;
        st.Ensure();
        if (_ctl.Mode == ViewerMode.Start || Session == null)
        {
            StartScreen.Draw(_ctl, st);
            return;
        }
        var view = Session.View();
        _board.DrawLabels(_cam, st.Number, st.RedNumber, st.Pips, st.Harbour);
        if (Session.HumanSeat >= 0)
        {
            _ctl.Human.DrawBoardSpots(Session, view, _board, _cam, st.Ui);
            var r = new Rect(LeftW, Screen.height - HumanH, Screen.width - LeftW - RightW, HumanH);
            st.Swatch(r, Session.IsHumanTurn ? new Color(1f, 0.92f, 0.3f) : new Color(0.3f, 0.3f, 0.33f));
            st.Swatch(new Rect(r.x + 3, r.y + 3, r.width - 6, r.height - 6), new Color(0.12f, 0.12f, 0.14f, 0.97f));
            _ctl.Human.DrawPanel(new Rect(r.x + 10, r.y + 6, r.width - 20, r.height - 12), Session, view, st.Label, st.Bold, st.Small, st.Ui);
        }
        if (Session.HasAdvisor) _advice.Draw(new Rect(LeftW, 0, Screen.width - LeftW - RightW, AdviceH), Session, _ctl.Human, _board, _cam, st);

        st.Background(new Rect(0, 0, LeftW, Screen.height));
        st.Background(new Rect(Screen.width - RightW, 0, RightW, Screen.height));
        PlayersPanel.Draw(new Rect(4, 4, LeftW - 8, Screen.height - 8), Session, view, st, showExplanations: !Table);
        _info.Draw(new Rect(Screen.width - RightW + 4, 4, RightW - 8, Screen.height - 8), _ctl, view, st, () => { if (Session != null) _board.Sync(Session.View()); });
    }
}
