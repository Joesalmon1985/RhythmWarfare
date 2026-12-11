using System;
using System.IO;
using System.Linq;
using Catan.Core;
using CatanOutbreak;
using CatanOutbreak.World;
using Outbreak.Core;
using UnityEngine;

/// <summary>
/// The 3D world viewer (docs/world/WORLD_DESIGN.md), step W1: the geography of a CATAN + Outbreak game as one
/// walkable prehistoric world. Cities stand at their real positions; each city's camps and the resource patches
/// they gather from surround it; trails and spirit routes join the cities. A spectator walks the ground (WASD,
/// right mouse to look, Shift to run), M toggles the overview, Tab steps through the cities.
/// Reads a new game's board (seed, player count) and changes nothing in it.
/// Command line: -game world [-players 3-6] [-seed N] [-worldshots folder] (screenshots for checking, then quit).
/// </summary>
public sealed class WorldViewer : MonoBehaviour
{
    private Camera _cam;
    private ViewerStyles _st;
    private WorldBuilder _world;
    private CombinedGame _game;
    private int _players = 4;
    private ulong _seed = 1;
    private string _seedText = "1";
    private bool _overview, _help = true;
    private int _cityIndex;
    private float _yaw, _pitch, _eye = 1.7f;
    private Vector3 _walkPos;
    private Light _sun;
    private static readonly Network Net = Network.World;

    // Screenshot run (-worldshots).
    private string _shotDir;
    private int _shotStep = -1, _shotWait;
    private string _report = "";

    private void Start()
    {
        var args = Environment.GetCommandLineArgs();
        for (int i = 0; i + 1 < args.Length; i++)
        {
            if (args[i] == "-players" && int.TryParse(args[i + 1], out var p)) _players = Mathf.Clamp(p, 3, 6);
            if (args[i] == "-seed" && ulong.TryParse(args[i + 1], out var s)) { _seed = s; _seedText = args[i + 1]; }
            if (args[i] == "-worldshots") _shotDir = args[i + 1];
        }
        _cam = Camera.main;
        if (_cam == null) { var go = new GameObject("Main Camera"); go.tag = "MainCamera"; _cam = go.AddComponent<Camera>(); }
        _cam.orthographic = false;
        _cam.fieldOfView = 60;
        _cam.cullingMask = ~0;
        _cam.clearFlags = CameraClearFlags.SolidColor;
        _cam.backgroundColor = new Color(0.62f, 0.76f, 0.88f);
        _cam.nearClipPlane = 0.2f; _cam.farClipPlane = 6000f;
        _cam.rect = new Rect(0, 0, 1, 1);
        _sun = new GameObject("Sun").AddComponent<Light>();
        _sun.type = LightType.Directional;
        _sun.transform.rotation = Quaternion.Euler(48, -35, 0);
        _sun.color = new Color(1f, 0.95f, 0.85f);
        _sun.intensity = 0.75f;
        _sun.shadows = LightShadows.Soft;
        QualitySettings.shadowDistance = 140;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.30f, 0.32f, 0.38f);
        Shader.SetGlobalVector("_WorldAmbient", new Vector4(0.42f, 0.44f, 0.50f, 1));
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = _cam.backgroundColor;
        _st = new ViewerStyles();
        if (_shotDir != null) { Directory.CreateDirectory(_shotDir); Application.runInBackground = true; _shotStep = 0; _shotWait = 5; }
        Rebuild();
    }

    private void OnDestroy()
    {
        if (_world != null) Destroy(_world.Root.gameObject);
        if (_sun != null) Destroy(_sun.gameObject);
        RenderSettings.fog = false;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Skybox;
    }

    private void Rebuild()
    {
        if (_world != null) Destroy(_world.Root.gameObject);
        _game = new CombinedGame(new CombinedConfig { Players = _players, Seed = _seed });
        _world = new WorldBuilder(_game.Catan.Board.Topo.Extended, _game.Catan.Board, transform);
        Debug.Log($"World built in {_world.BuildSeconds:0.0} s: {_world.L.Report()}");
        GoToCity(Net.StartCity);
    }

    // ------------------------------------------------------------------ cameras

    private void GoToCity(int c)
    {
        _cityIndex = c;
        _overview = false;
        var centre = _world.L.City[c];
        float back = (float)_world.L.ClusterRadius[c] + 9f;
        _walkPos = new Vector3((float)centre.X, 0, (float)centre.Z - back);
        _yaw = 0;
        LookAtCity();
    }

    /// <summary>Tilt the view so the current city's camp sits in the middle of the screen.</summary>
    private void LookAtCity()
    {
        var centre = _world.L.City[_cityIndex];
        float ground = Mathf.Max(0, _world.HeightAt(_walkPos.x, _walkPos.z));
        float target = _world.HeightAt((float)centre.X, (float)centre.Z) + 1f;
        float dist = Vector2.Distance(new Vector2(_walkPos.x, _walkPos.z), new Vector2((float)centre.X, (float)centre.Z));
        _pitch = Mathf.Atan2(ground + _eye - target, dist) * Mathf.Rad2Deg;
    }

    private void Update()
    {
        if (_world == null) return;
        if (_shotStep >= 0) { ShotRun(); return; }
        if (GUIUtility.hotControl != 0) return;
        if (Input.GetKeyDown(KeyCode.M)) _overview = !_overview;
        if (Input.GetKeyDown(KeyCode.H)) _help = !_help;
        if (Input.GetKeyDown(KeyCode.Tab))
        {
            int n = Net.CityCount, step = Input.GetKey(KeyCode.LeftShift) ? -1 : 1;
            GoToCity((_cityIndex + step + n) % n);
        }
        if (_overview) { if (Input.GetMouseButtonDown(0)) PickFromOverview(); return; }

        if (Input.GetMouseButton(1))
        {
            _yaw += Input.GetAxis("Mouse X") * 3f;
            _pitch = Mathf.Clamp(_pitch - Input.GetAxis("Mouse Y") * 3f, -80, 85);
        }
        float speed = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ? 40f : 7f;
        var fwd = Quaternion.Euler(0, _yaw, 0) * Vector3.forward;
        var right = Quaternion.Euler(0, _yaw, 0) * Vector3.right;
        var move = Vector3.zero;
        if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) move += fwd;
        if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) move -= fwd;
        if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) move += right;
        if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) move -= right;
        if (Input.GetKey(KeyCode.E)) _eye = Mathf.Min(120, _eye + 20 * Time.deltaTime);
        if (Input.GetKey(KeyCode.Q)) _eye = Mathf.Max(1.7f, _eye - 20 * Time.deltaTime);
        _walkPos += move.normalized * speed * Time.deltaTime;
        var b = _world.WorldBounds;
        _walkPos.x = _world.WrapX(_walkPos.x);              // walk off one side of the world, come in at the other
        _walkPos.z = Mathf.Clamp(_walkPos.z, b.min.z, b.max.z);
        _cityIndex = NearestCity(_walkPos);
    }

    private void LateUpdate()
    {
        if (_world == null) return;
        if (_overview)
        {
            // Fit the land (cities plus margin) on screen, looking down at 70 degrees.
            var b = _world.WorldBounds;
            float aspect = (float)Screen.width / Mathf.Max(1, Screen.height - 44 * _st.Ui);
            float vt = Mathf.Tan(_cam.fieldOfView * 0.5f * Mathf.Deg2Rad), ht = vt * aspect;
            // (the near, southern edge is closer to the camera, so the height needs more room than the 70-degree tilt suggests)
            float dist = Mathf.Max(b.size.x * 0.5f / ht, b.size.z * 0.5f / vt * 1.15f);
            var rotO = Quaternion.Euler(70, 0, 0);
            _cam.transform.SetPositionAndRotation(new Vector3(b.center.x, 0, b.center.z) - rotO * Vector3.forward * dist, rotO);
            RenderSettings.fogStartDistance = 5000; RenderSettings.fogEndDistance = 9000;
        }
        else
        {
            float ground = Mathf.Max(_world.HeightAt(_walkPos.x, _walkPos.z), 0f);
            _walkPos.y = ground + _eye;
            _cam.transform.SetPositionAndRotation(_walkPos, Quaternion.Euler(_pitch, _yaw, 0));
            RenderSettings.fogStartDistance = 150 + _eye * 4; RenderSettings.fogEndDistance = 650 + _eye * 12;
        }
        // Labels face the camera and stay readable from afar.
        var rot = _cam.transform.rotation;
        foreach (var tm in _world.Labels)
        {
            var t = tm.transform;
            bool city = _world.CityLabels.Contains(t);
            t.gameObject.SetActive(city || !_overview);      // the overview shows only city names
            t.rotation = rot;
            float d = Vector3.Distance(_cam.transform.position, t.position);
            t.localScale = Vector3.one * Mathf.Clamp(d / 40f, 1f, _overview ? 40f : 6f) * (_overview ? 0.6f : 1f);
        }
    }

    private int NearestCity(Vector3 p)
    {
        int best = 0; double bd = double.MaxValue;
        for (int c = 0; c < _world.L.City.Length; c++)
        {
            double d = _world.L.WrappedDistance(_world.L.City[c], new P2(p.x, p.z));
            if (d < bd) { bd = d; best = c; }
        }
        return best;
    }

    private void PickFromOverview()
    {
        var ray = _cam.ScreenPointToRay(Input.mousePosition);
        if (Mathf.Abs(ray.direction.y) < 1e-4f) return;
        float t = (1f - ray.origin.y) / ray.direction.y;
        var hit = ray.origin + ray.direction * t;
        int c = NearestCity(hit);
        if (_world.L.WrappedDistance(_world.L.City[c], new P2(hit.x, hit.z)) < 120) GoToCity(c);
    }

    // ------------------------------------------------------------------ panel

    private void OnGUI()
    {
        if (_world == null) return;
        _st.Ensure();
        float ui = _st.Ui;
        var bar = new Rect(0, 0, Screen.width, 44 * ui);
        _st.Background(bar);
        GUILayout.BeginArea(new Rect(8 * ui, 6 * ui, Screen.width - 16 * ui, 34 * ui));
        GUILayout.BeginHorizontal();
        GUILayout.Label("CATAN + Outbreak — 3D world (W1: geography)", _st.Bold, GUILayout.Width(380 * ui));
        GUILayout.Label($"Players: {_players}", _st.Label, GUILayout.Width(90 * ui));
        if (GUILayout.Button("−", GUILayout.Width(28 * ui)) && _players > 3) { _players--; Rebuild(); }
        if (GUILayout.Button("+", GUILayout.Width(28 * ui)) && _players < 6) { _players++; Rebuild(); }
        GUILayout.Label("Seed", _st.Label, GUILayout.Width(40 * ui));
        _seedText = GUILayout.TextField(_seedText, GUILayout.Width(80 * ui));
        if (GUILayout.Button("New board", GUILayout.Width(100 * ui)) && ulong.TryParse(_seedText, out var s)) { _seed = s; Rebuild(); }
        if (GUILayout.Button(_overview ? "Walk (M)" : "Overview (M)", GUILayout.Width(120 * ui))) _overview = !_overview;
        GUILayout.FlexibleSpace();
        if (GUILayout.Button("Flat viewer", GUILayout.Width(120 * ui))) GameSwitch.Show(GameSwitch.Combined);
        GUILayout.EndHorizontal();
        GUILayout.EndArea();

        // Where am I: the nearest city, its camps and the patches they gather from.
        int c = _cityIndex;
        var lines = new System.Text.StringBuilder();
        lines.AppendLine($"{Net.Names[c]}  ({RegionName(Net.Region[c])})");
        int camps = _world.L.Map.Vertices[c].Length;
        lines.AppendLine(camps == 1 ? "1 camp site" : $"{camps} camp sites");
        foreach (var pa in _world.L.PatchesOf(c))
        {
            var t = _world.Board.HexTerrain[pa.Hex];
            int num = _world.Board.HexNumber[pa.Hex];
            lines.AppendLine($"  {WorldBuilder.ResourceName(t)}{(num > 0 ? $", stone {num}" : "")}  (hex {pa.Hex})");
        }
        lines.Append("Spirit routes to: " + string.Join(", ", Net.Neighbours[c].Select(n => Net.Names[n])));
        var info = new Rect(8 * ui, 52 * ui, 430 * ui, (22 + 18 * (camps + _world.L.PatchesOf(c).Count() + 3)) * ui);
        _st.Swatch(info, new Color(0.08f, 0.09f, 0.11f, 0.8f));
        GUI.Label(new Rect(info.x + 8 * ui, info.y + 6 * ui, info.width - 16 * ui, info.height), lines.ToString(), _st.Small);

        if (_help)
        {
            var help = new Rect(Screen.width - 420 * ui, 52 * ui, 412 * ui, 160 * ui);
            _st.Swatch(help, new Color(0.08f, 0.09f, 0.11f, 0.8f));
            GUI.Label(new Rect(help.x + 8 * ui, help.y + 6 * ui, help.width - 16 * ui, help.height),
                "WASD / arrows: walk    Shift: run\nEvery link and trail is walkable; the world wraps east-west\nRight mouse: look around\nE / Q: rise / back to the ground\nM: overview (click a city to go there)\nTab / Shift+Tab: next / previous city\nH: hide this help", _st.Small);
        }
    }

    private static string RegionName(int r) => r == 0 ? "Americas" : r == 1 ? "Europe" : r == 2 ? "Africa & Middle East" : "Asia-Pacific";

    // ------------------------------------------------------------------ screenshot run

    private static readonly string[] ShotCities = { "New York", "Cairo", "Berlin", "Tokyo", "Sao Paulo" };

    private void ShotRun()
    {
        if (_shotWait-- > 0) return;
        int s = _shotStep;
        string world = _players >= 5 ? "extended" : "base";
        if (s == 0)
        {
            _report += $"world {world}: built in {_world.BuildSeconds:0.0} s; {_world.L.Report()}\n";
            _overview = true; _shotStep++; _shotWait = 6; return;
        }
        if (s == 1) { Shot($"world_{world}_overview"); _shotStep++; _shotWait = 3; return; }
        int k = s - 2;
        if (k < ShotCities.Length * 2)
        {
            int city = Net.City(ShotCities[k / 2]);
            if (k % 2 == 0)
            {
                GoToCity(city);
                _eye = k / 2 == 1 ? 22f : 1.7f;                  // one from higher up
                LookAtCity();
                _shotWait = 6; _shotStep++; return;
            }
            Shot($"world_{world}_{ShotCities[k / 2].Replace(' ', '_').ToLowerInvariant()}");   // captured at the end of this frame
            _shotStep++; _shotWait = 3; return;
        }
        int r = k - ShotCities.Length * 2;
        if (r < ShotRoutes.Length * 2)
        {
            var (from, to) = ShotRoutes[r / 2];
            if (r % 2 == 0) { StandOnRoute(Net.City(from), Net.City(to)); _shotWait = 6; _shotStep++; return; }
            Shot($"world_{world}_route_{from.Replace(' ', '_').ToLowerInvariant()}_{to.Replace(' ', '_').ToLowerInvariant()}");
            _shotStep++; _shotWait = 3; return;
        }
        if (_players < 5) { _players = 5; Rebuild(); _shotStep = 0; _shotWait = 6; return; }
        _report += "screenshots taken: overview, " + string.Join(", ", ShotCities) + " and the New York-Dublin and Los Angeles-Tokyo routes, for both boards\n";
        File.WriteAllText(Path.Combine(_shotDir, "result.txt"), _report);
        Application.Quit();
        _shotStep = -1;
    }

    // Walking a long link: across the Atlantic, and across the Pacific seam (the world wraps).
    private static readonly (string, string)[] ShotRoutes = { ("New York", "Dublin"), ("Los Angeles", "Tokyo") };

    /// <summary>Stand a little above the middle of the walkable route between two linked cities, looking along it.</summary>
    private void StandOnRoute(int a, int b)
    {
        var route = _world.L.Routes.First(x => x.Link && ((x.From == a && x.To == b) || (x.From == b && x.To == a)));
        var start = route.From == a ? route.A : route.B; var end = route.From == a ? route.B : route.A;
        var mid = start + (end - start) * 0.45;
        _overview = false;
        _walkPos = new Vector3(_world.WrapX((float)mid.X), 0, (float)mid.Z);
        _yaw = Mathf.Atan2((float)(end.X - start.X), (float)(end.Z - start.Z)) * Mathf.Rad2Deg;
        _eye = 6; _pitch = 12;
        _cityIndex = NearestCity(_walkPos);
    }

    private void Shot(string name) => ScreenCapture.CaptureScreenshot(Path.Combine(_shotDir, name + ".png"));
}
