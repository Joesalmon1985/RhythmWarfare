using System;
using System.Collections.Generic;
using Catan.Core;
using Catan.Runner;
using UnityEngine;

/// <summary>
/// Controls for a person playing one seat. Every button and board spot comes from the engine's own list of
/// legal actions (or, for a trade offer, Game.IsLegal), and the chosen action is handed back to the viewer,
/// which passes it to the engine. Nothing here decides what is allowed.
/// </summary>
public sealed class HumanControls
{
    private enum BuildMode { None, Road, Settlement, City }

    private readonly List<GameAction> _legal = new List<GameAction>();
    private BuildMode _mode;
    private int _giveRes = -1, _getRes = -1;            // maritime trade selection
    private readonly int[] _offerGive = new int[5], _offerGet = new int[5];
    private int _lastTurnKey = -1;

    /// <summary>The action the person picked this frame, applied by the viewer in Update.</summary>
    public GameAction? Picked;

    private static readonly string[] R = BoardRenderer.ResourceShort;

    public void Refresh(PlaybackSession s)
    {
        s.HumanLegalActions(_legal);
        int key = s.Game.Turn * 2 + (s.Game.InPairedPhase ? 1 : 0);
        if (key != _lastTurnKey) { _lastTurnKey = key; _mode = BuildMode.None; Array.Clear(_offerGive, 0, 5); Array.Clear(_offerGet, 0, 5); _giveRes = _getRes = -1; }
        if (_mode == BuildMode.Road && !Has(ActionType.PlaceRoad)) _mode = BuildMode.None;
        if (_mode == BuildMode.Settlement && !Has(ActionType.PlaceSettlement)) _mode = BuildMode.None;
        if (_mode == BuildMode.City && !Has(ActionType.BuildCity)) _mode = BuildMode.None;
    }

    private bool Has(ActionType t) { foreach (var a in _legal) if (a.Type == t) return true; return false; }
    private bool Find(ActionType t, int arg, out GameAction found)
    {
        foreach (var a in _legal) if (a.Type == t && a.Arg == arg) { found = a; return true; }
        found = default; return false;
    }

    private void Pick(GameAction a) { Picked = a; }

    // ---------------------------------------------------------------- board spots

    /// <summary>Clickable spots on the board for placements and the robber. Call from OnGUI after the board labels.</summary>
    public void DrawBoardSpots(PlaybackSession s, BoardRenderer board, Camera cam, float ui)
    {
        if (!s.IsHumanTurn) return;
        var phase = s.Game.Phase;
        bool roads = phase == Phase.SetupRoad || phase == Phase.RoadBuilding || _mode == BuildMode.Road;
        bool settlements = phase == Phase.SetupSettlement || _mode == BuildMode.Settlement;
        bool cities = _mode == BuildMode.City;
        bool robber = phase == Phase.MoveRobber;
        float size = 22 * ui;
        if (_spot == null)
        {
            _spot = new GUIStyle(GUI.skin.button) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(15 * ui) };
            _spot.normal.background = Solid(new Color(1f, 0.88f, 0.1f)); _spot.normal.textColor = Color.black;
            _spot.hover.background = Solid(Color.white); _spot.hover.textColor = Color.black;
            _spot.active.background = Solid(new Color(0.2f, 0.9f, 0.2f)); _spot.active.textColor = Color.black;
        }
        foreach (var a in _legal)
        {
            Vector2 p;
            if (roads && a.Type == ActionType.PlaceRoad) p = board.EdgeScreen(cam, a.Arg);
            else if (settlements && a.Type == ActionType.PlaceSettlement) p = board.VertexScreen(cam, a.Arg);
            else if (cities && a.Type == ActionType.BuildCity) p = board.VertexScreen(cam, a.Arg);
            else if (robber && a.Type == ActionType.MoveRobber) p = board.HexScreen(cam, a.Arg) + new Vector2(0, 34 * ui);
            else continue;
            if (GUI.Button(new Rect(p.x - size / 2, p.y - size / 2, size, size), robber ? "R" : "+", _spot)) Pick(a);
        }
    }

    private GUIStyle _spot;

    private static Texture2D Solid(Color c)
    {
        var t = new Texture2D(1, 1); t.SetPixel(0, 0, c); t.Apply();
        return t;
    }

    // ---------------------------------------------------------------- panel

    private GUIStyle _l;

    public void DrawPanel(Rect area, PlaybackSession s, GUIStyle label, GUIStyle bold, GUIStyle small, float ui)
    {
        _l = label;
        var g = s.Game;
        int me = s.HumanSeat;
        GUILayout.BeginArea(area);
        var hand = g.Hand[me];
        var cards = new int[5]; var playable = new int[5];
        foreach (var c in g.DevHand[me]) { cards[(int)c.Card]++; if (c.BoughtTurn < g.Turn) playable[(int)c.Card]++; }
        string cardText = "";
        for (int c = 0; c < 5; c++) if (cards[c] > 0) cardText += $"  {EventText.CardNames[c]} ×{cards[c]}";
        GUILayout.Label($"<b>You are {s.Names[me]}</b>   VP {g.TotalVictoryPoints(me)}   Hand: Brick {hand[0]}  Wood {hand[1]}  Wool {hand[2]}  Wheat {hand[3]}  Ore {hand[4]}" +
                        (cardText.Length > 0 ? "   Cards:" + cardText : ""), label);

        if (g.IsOver)
        {
            GUILayout.Label(g.Winner == me ? "<color=#7dff7d><b>You win!</b></color>" : g.Winner >= 0 ? $"{s.Names[g.Winner]} wins." : "Game truncated.", bold);
            GUILayout.EndArea();
            return;
        }
        if (!s.IsHumanTurn)
        {
            int cp = g.CurrentPlayer;
            GUILayout.Label(cp >= 0 ? $"Waiting for {s.Names[cp]} ({g.Phase})…" : "…", small);
            GUILayout.EndArea();
            return;
        }

        switch (g.Phase)
        {
            case Phase.SetupSettlement: GUILayout.Label("Place a starting settlement: click a yellow + on the board.", bold); break;
            case Phase.SetupRoad: GUILayout.Label("Place a starting road next to it: click a yellow +.", bold); break;
            case Phase.RoadBuilding: GUILayout.Label($"Road Building: place a free road ({g.FreeRoadsLeft} left). Click a yellow +.", bold); EndTurnIfLegal(); break;
            case Phase.MoveRobber: GUILayout.Label("Move the robber: click an R on the hex you want to block.", bold); break;
            case Phase.PreRoll: PreRoll(g); break;
            case Phase.Discard: Discard(g, me); break;
            case Phase.Steal: Steal(s, g); break;
            case Phase.YearOfPlenty:
                GUILayout.Label($"Year of Plenty: take a resource ({g.FreeResourcesLeft} left).", bold);
                ResourceButtons(ActionType.TakeResource);
                break;
            case Phase.TradeResponse: Respond(s, g); break;
            case Phase.TradeConfirm: Confirm(s, g); break;
            case Phase.Main: Main(s, g, me, label, small, ui); break;
            default: GUILayout.Label(g.Phase.ToString(), label); break;
        }
        GUILayout.EndArea();
    }

    private void EndTurnIfLegal()
    {
        if (Find(ActionType.EndTurn, 0, out var e) && GUILayout.Button("End turn")) Pick(e);
    }

    private void PreRoll(Game g)
    {
        GUILayout.BeginHorizontal();
        if (Find(ActionType.RollDice, 0, out var roll) && GUILayout.Button("Roll dice", GUILayout.Height(30))) Pick(roll);
        if (Find(ActionType.PlayKnight, 0, out var k) && GUILayout.Button("Play Knight first")) Pick(k);
        GUILayout.EndHorizontal();
    }

    private void Discard(Game g, int me)
    {
        GUILayout.Label($"A 7 was rolled: discard {g.PendingDiscard[me]} more card(s). Pick one at a time:", _l);
        ResourceButtons(ActionType.Discard);
    }

    private void ResourceButtons(ActionType type)
    {
        GUILayout.BeginHorizontal();
        for (int r = 0; r < 5; r++)
        {
            GUI.enabled = Find(type, r, out var a);
            if (GUILayout.Button(R[r]) && GUI.enabled) Pick(a);
        }
        GUI.enabled = true;
        GUILayout.EndHorizontal();
    }

    private void Steal(PlaybackSession s, Game g)
    {
        GUILayout.Label("Steal a random card from:", _l);
        GUILayout.BeginHorizontal();
        foreach (var a in _legal)
            if (a.Type == ActionType.StealFrom && GUILayout.Button($"{s.Names[a.Arg]} ({g.HandSize(a.Arg)} cards)")) Pick(a);
        GUILayout.EndHorizontal();
    }

    private void Respond(PlaybackSession s, Game g)
    {
        int from = g.TurnOwner;
        GUILayout.Label($"{s.Names[from]} offers {Bundle.ToText(g.TradeGive)} for your {Bundle.ToText(g.TradeGet)}.", _l);
        GUILayout.BeginHorizontal();
        GUI.enabled = Find(ActionType.AcceptTrade, 0, out var acc);
        if (GUILayout.Button(GUI.enabled ? "Accept" : "Accept (you lack the cards)") && GUI.enabled) Pick(acc);
        GUI.enabled = true;
        if (Find(ActionType.RejectTrade, 0, out var rej) && GUILayout.Button("Reject")) Pick(rej);
        GUILayout.EndHorizontal();
    }

    private void Confirm(PlaybackSession s, Game g)
    {
        GUILayout.Label($"Your offer: {Bundle.ToText(g.TradeGive)} for {Bundle.ToText(g.TradeGet)}. Choose who to trade with:", _l);
        GUILayout.BeginHorizontal();
        bool any = false;
        foreach (var a in _legal)
            if (a.Type == ActionType.ConfirmTrade) { any = true; if (GUILayout.Button("Trade with " + s.Names[a.Arg])) Pick(a); }
        if (!any) GUILayout.Label("Nobody accepted.", _l);
        if (Find(ActionType.CancelTrade, 0, out var c) && GUILayout.Button("Withdraw offer")) Pick(c);
        GUILayout.EndHorizontal();
    }

    private void Main(PlaybackSession s, Game g, int me, GUIStyle label, GUIStyle small, float ui)
    {
        // Row 1: turn, building, cards.
        GUILayout.BeginHorizontal();
        if (Find(ActionType.EndTurn, 0, out var end) && GUILayout.Button("End turn", GUILayout.Height(28 * ui))) Pick(end);
        ModeButton("Build road", BuildMode.Road, ActionType.PlaceRoad);
        ModeButton("Build settlement", BuildMode.Settlement, ActionType.PlaceSettlement);
        ModeButton("Build city", BuildMode.City, ActionType.BuildCity);
        GUI.enabled = Find(ActionType.BuyDevCard, 0, out var buy);
        if (GUILayout.Button("Buy card") && GUI.enabled) Pick(buy);
        GUI.enabled = true;
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        GUILayout.Label("Play:", small, GUILayout.Width(40 * ui));
        CardButton("Knight", ActionType.PlayKnight);
        CardButton("Road Building", ActionType.PlayRoadBuilding);
        CardButton("Year of Plenty", ActionType.PlayYearOfPlenty);
        for (int r = 0; r < 5; r++)
        {
            GUI.enabled = Find(ActionType.PlayMonopoly, r, out var mono);
            if (GUILayout.Button("Monopoly " + R[r]) && GUI.enabled) Pick(mono);
        }
        GUI.enabled = true;
        GUILayout.EndHorizontal();

        // Row 2: trade with the supply.
        GUILayout.BeginHorizontal();
        GUILayout.Label("Supply, give:", small, GUILayout.Width(90 * ui));
        for (int r = 0; r < 5; r++)
        {
            bool can = false;
            foreach (var a in _legal) if (a.Type == ActionType.MaritimeTrade && a.Arg == r) can = true;
            GUI.enabled = can;
            if (GUILayout.Toggle(_giveRes == r, $"{g.MaritimeRate(me, r)} {R[r]}", "Button") && can) _giveRes = r;
        }
        GUI.enabled = true;
        GUILayout.Label("get", small, GUILayout.Width(28 * ui));
        for (int r = 0; r < 5; r++)
            if (GUILayout.Toggle(_getRes == r, R[r], "Button")) _getRes = r;
        GameAction mt = default; bool okMt = false;
        foreach (var a in _legal) if (a.Type == ActionType.MaritimeTrade && a.Arg == _giveRes && a.Arg2 == _getRes) { mt = a; okMt = true; }
        GUI.enabled = okMt;
        if (GUILayout.Button("Trade") && okMt) { Pick(mt); _giveRes = _getRes = -1; }
        GUI.enabled = true;
        GUILayout.EndHorizontal();

        // Row 3: offer to the other players.
        GUILayout.BeginHorizontal();
        GUILayout.Label("Offer:", small, GUILayout.Width(55 * ui));
        Counters(_offerGive, g.Hand[me]);
        GUILayout.Label("for", small, GUILayout.Width(24 * ui));
        Counters(_offerGet, null);
        var offer = GameAction.Propose(_offerGive, _offerGet);
        bool legalOffer = g.IsLegal(offer);
        GUI.enabled = legalOffer;
        if (GUILayout.Button("Offer") && legalOffer) Pick(offer);
        GUI.enabled = true;
        GUILayout.EndHorizontal();
        if (_mode != BuildMode.None) GUILayout.Label("Click a yellow + on the board (or press the build button again to cancel).", small);
    }

    private void ModeButton(string text, BuildMode mode, ActionType type)
    {
        bool can = Has(type);
        GUI.enabled = can;
        bool on = GUILayout.Toggle(_mode == mode, text, "Button");
        if (can) { if (on && _mode != mode) _mode = mode; else if (!on && _mode == mode) _mode = BuildMode.None; }
        GUI.enabled = true;
    }

    private void CardButton(string text, ActionType type)
    {
        GUI.enabled = Find(type, 0, out var a);
        if (GUILayout.Button(text) && GUI.enabled) Pick(a);
        GUI.enabled = true;
    }

    private static void Counters(int[] c, int[] cap)
    {
        for (int r = 0; r < 5; r++)
        {
            if (GUILayout.Button(c[r] > 0 ? $"{c[r]} {R[r]}" : R[r])) c[r] = (c[r] + 1) % ((cap != null ? Mathf.Min(cap[r], 9) : 9) + 1);
        }
        if (GUILayout.Button("clear")) Array.Clear(c, 0, 5);
    }
}
