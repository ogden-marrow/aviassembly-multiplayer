using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AviassemblyMultiplayer
{
    /// <summary>The mod's interface, drawn with the game's own font, shapes and buttons.</summary>
    public class GameUI
    {
        static readonly Color Ink = new Color(0.196f, 0.196f, 0.196f);
        static readonly Color Faint = new Color(0.45f, 0.45f, 0.45f);
        static readonly Color Grey = new Color(0.868f, 0.868f, 0.868f);
        static readonly Color Card = new Color(0.95f, 0.95f, 0.95f);
        static readonly Color Orange = new Color(0.96f, 0.62f, 0.25f);
        static readonly Color Green = new Color(0.30f, 0.69f, 0.31f);
        static readonly Color Amber = new Color(0.95f, 0.65f, 0.15f);
        static readonly Color Red = new Color(0.80f, 0.22f, 0.20f);
        static readonly Color Idle = new Color(0.60f, 0.60f, 0.60f);

        const int MaxRows = 8;

        readonly Multiplayer mod;
        TMP_FontAsset font;
        Sprite rounded, circle;

        GameObject canvas, panel, dim, invite, toast, missionsCard;
        Image panelDot;
        TextMeshProUGUI missionsText, statusText, inviteText, toastText, help;
        GameObject hostButton, inviteButton, shareButton, startButton, leave, playersCard, savesCard;
        TextMeshProUGUI shareText, startText, savesTitle;
        readonly List<(GameObject button, Image image, TextMeshProUGUI text)> saveButtons = new List<(GameObject, Image, TextMeshProUGUI)>();
        bool wasConnected, wasAtTitle;
        GameObject updateBox, updateYes, updateNo;
        TextMeshProUGUI updateText, updateYesText;
        string updateVersion;
        enum UpdateStep { None, Offered, Downloading, Ready, Failed }
        UpdateStep updateStep;

        /// <summary>A newer version exists: ask whether to install it.</summary>
        public void OfferUpdate(string version) { updateVersion = version; updateStep = UpdateStep.Offered; }
        readonly List<(GameObject row, TextMeshProUGUI name, TextMeshProUGUI state)> rows = new List<(GameObject, TextMeshProUGUI, TextMeshProUGUI)>();
        readonly List<TextMeshProUGUI> tags = new List<TextMeshProUGUI>();
        GameObject menuButton, pauseButton;
        PhotoModeManager photo;
        float toastUntil, nextSearch;
        bool screenClear = true;

        public GameUI(Multiplayer mod) { this.mod = mod; }

        public void Toggle() { if (panel != null) panel.SetActive(!panel.activeSelf); }
        public void Open() { if (panel != null) panel.SetActive(true); }

        /// <summary>The Multiplayer button: opens the window and, if not in a lobby yet, starts one to invite friends to.</summary>
        void OpenLobby()
        {
            Open();
            var steam = mod.Steam;
            if (steam.Ready && !steam.Connected && !steam.Busy && steam.PendingInvite == null) steam.Host();
        }

        public void Toast(string text)
        {
            if (toast == null) return;
            toastText.text = text;
            toastUntil = Time.unscaledTime + 4f;
        }

        public void Refresh()
        {
            if (canvas == null && !Build()) return;
            if (Time.unscaledTime >= nextSearch)
            {
                nextSearch = Time.unscaledTime + 0.5f;
                AddMainMenuButton();
                AddPauseMenuButton();
                photo = UnityEngine.Object.FindFirstObjectByType<PhotoModeManager>();
            }

            var steam = mod.Steam;
            int players = steam.Peers.Count + 1;
            Color color; string text;
            if (mod.Faulted) { color = Red; text = "Multiplayer error"; }
            else if (!steam.Ready) { color = Red; text = "Multiplayer: no Steam"; }
            else if (steam.Busy) { color = Amber; text = "Connecting..."; }
            else if (steam.Connected) { color = Green; text = players == 1 ? "Online, waiting for friends" : $"Online, {players} players"; }
            else { color = Idle; text = "Multiplayer ready"; }
            panelDot.color = color;
            // Photo mode hides the game's interface, so hide ours too.
            screenClear = photo == null || photo.regularCanvas == null || photo.regularCanvas.isActiveAndEnabled;

            // The game's radio, mission popups and warnings come first.
            bool busy = GameIsTalking();
            // A message that had to wait stays up once the way is clear.
            if (busy && toastUntil > Time.unscaledTime) toastUntil = Time.unscaledTime + 4f;

            toast.SetActive(!busy && Time.unscaledTime < toastUntil);
            invite.SetActive(!busy && steam.PendingInvite.HasValue);
            updateBox.SetActive(updateStep != UpdateStep.None && !busy);
            if (updateBox.activeSelf)
            {
                updateText.text = updateStep == UpdateStep.Offered ? $"A new version of the multiplayer mod is out ({updateVersion})."
                    : updateStep == UpdateStep.Downloading ? "Updating..."
                    : updateStep == UpdateStep.Ready ? "Updated. Restart the game to finish."
                    : "The update could not be downloaded. Try again later.";
                updateYes.SetActive(updateStep == UpdateStep.Offered || updateStep == UpdateStep.Ready || updateStep == UpdateStep.Failed);
                updateYesText.text = updateStep == UpdateStep.Offered ? "Update now" : "OK";
                updateNo.SetActive(updateStep == UpdateStep.Offered);
            }
            if (invite.activeSelf) inviteText.text = steam.PendingInviteFrom + " invited you to fly";

            // Joining or hosting a lobby at the title screen opens the lobby.
            var game = Singleton<GameManager>.Instance;
            bool atTitle = game != null && game.inMenu && !game.Loading;
            if (steam.Connected && !wasConnected && atTitle) panel.SetActive(true);
            wasConnected = steam.Connected;
            // The lobby's job is done once the game is open.
            if (wasAtTitle && game != null && !game.inMenu && !game.Loading) panel.SetActive(false);
            if (game != null && !game.Loading) wasAtTitle = atTitle;

            if (!panel.activeSelf) { dim.SetActive(false); return; }
            dim.SetActive(game != null && game.inMenu);
            var shared = mod.Shared;
            bool sharing = shared.State != SharedSave.Role.None;
            bool lobby = steam.Connected && atTitle && !sharing;
            bool isHost = steam.IsHost;

            statusText.text = mod.Faulted ? "Something went wrong. Details are in BepInEx/LogOutput.log."
                : !steam.Ready ? "Steam is not connected. Start the game through Steam."
                : !steam.Connected ? (steam.Status == "Not connected" ? "Host a game, or accept a friend's Steam invite." : steam.Status)
                : shared.State == SharedSave.Role.Loading ? $"Loading {Plain(shared.Partner)}'s save..."
                : shared.Starting ? (isHost ? "Starting..." : "The host is starting. Get ready...")
                : lobby ? (isHost ? (steam.Peers.Count == 0 ? "Invite friends, choose a save, then press Play." : shared.Chosen == null ? "Choose a save, then press Play." : "Press Play when everyone is here.")
                    : shared.Chosen == null ? "Waiting for the host to choose a save." : $"The host chose {Plain(shared.Chosen)}. Waiting for Play.")
                : text;

            hostButton.SetActive(steam.Ready && !steam.Connected);
            // Host at the title screen: pick a save and start.
            bool picking = lobby && isHost && !shared.Starting;
            savesCard.SetActive(picking);
            if (picking)
            {
                var saves = SharedSave.RecentSaves();
                savesTitle.text = saves.Count == 0 ? "No saves yet. Start a new game first." : "Choose a save";
                for (int i = 0; i < saveButtons.Count; i++)
                {
                    var (button, image, label) = saveButtons[i];
                    button.SetActive(i < saves.Count);
                    if (i >= saves.Count) continue;
                    bool selected = saves[i].name == shared.Chosen;
                    image.color = selected ? Orange : Color.white;
                    label.color = selected ? Color.white : Ink;
                    label.text = Plain(saves[i].name) + "  <color=" + (selected ? "#ffffffb0" : "#8a8a8a") + ">" + Ago(saves[i].time) + "</color>";
                }
            }
            startButton.SetActive(picking);
            startText.text = shared.Chosen == null ? "Play" : "Play " + Plain(shared.Chosen);
            startButton.GetComponent<Image>().color = shared.Chosen == null ? Grey : Orange;
            startText.color = shared.Chosen == null ? Faint : Color.white;
            inviteButton.SetActive(steam.Connected && !shared.Starting);
            // Alone in the lobby, inviting is the next thing to do.
            bool alone = steam.Peers.Count == 0;
            inviteButton.GetComponent<Image>().color = alone ? Orange : Grey;
            inviteButton.GetComponentInChildren<TextMeshProUGUI>().color = alone ? Color.white : Ink;
            // In a game: bring friends into it, or stop.
            // Leaving stops sharing too, so there is only one way out.
            shareButton.SetActive(steam.Connected && !atTitle && !sharing && shared.CanShare);
            shareText.text = sharing ? "Stop sharing this save" : "Bring friends into this save";
            leave.SetActive(steam.Connected);
            leave.GetComponentInChildren<TextMeshProUGUI>().text = atTitle ? "Leave lobby" : "Leave multiplayer";
            help.gameObject.SetActive(!steam.Connected || sharing);
            help.text = !steam.Connected ? "Your friends need this mod too. Lobbies are open to Steam friends only."
                : SharingHelp(shared);

            var missionList = sharing && !atTitle ? Missions.Describe() : "";
            missionsCard.SetActive(missionList.Length > 0);
            missionsText.text = missionList;

            var list = mod.Players().ToList();
            if (steam.Connected) list.Insert(0, ("You", (isHost ? "host, " : "") + (LocalPlane.Flying ? "flying" : atTitle ? "in the lobby" : "in the game")));
            playersCard.SetActive(list.Count > 0);
            for (int i = 0; i < rows.Count; i++)
            {
                rows[i].row.SetActive(i < list.Count);
                if (i >= list.Count) continue;
                rows[i].name.text = Plain(list[i].name);
                rows[i].state.text = list[i].state;
            }
        }

        static string Ago(System.DateTime time)
        {
            var span = System.DateTime.UtcNow - time;
            return span.TotalMinutes < 1 ? "just now" : span.TotalHours < 1 ? $"{(int)span.TotalMinutes} min ago"
                : span.TotalDays < 1 ? $"{(int)span.TotalHours} h ago" : $"{(int)span.TotalDays} d ago";
        }

        static string SharingHelp(SharedSave shared)
        {
            switch (shared.State)
            {
                case SharedSave.Role.Host: return "Friends in this save share your scrap, parts, map and missions, and earn what you earn.";
                case SharedSave.Role.Guest: return $"You share {Plain(shared.Partner)}'s scrap, parts, map and missions, and earn what they earn.";
            }
            return "";
        }

        static bool GameIsTalking()
        {
            if (!LocalPlane.Flying) return false;
            var radio = Singleton<QuestAdditionUI>.Instance;
            if (radio != null && radio.IsOpen()) return true;
            var warnings = Singleton<FlightWarningManager>.Instance;
            return warnings != null && warnings.flightWarning != null && warnings.flightWarning.gameObject.activeInHierarchy;
        }

        // Player names are other people's text: keep TextMeshPro from reading tags in them.
        static string Plain(string name) => "<noparse>" + (name ?? "?").Replace("</noparse>", "") + "</noparse>";

        GameObject workshop;
        RawImage workshopPicture;
        TextMeshProUGUI workshopTitle;
        bool workshopSmall;

        /// <summary>The plane a friend is building right now, turning slowly in a corner. Click it to fold it away.</summary>
        public void DrawWorkshop(string name, WorkshopView view)
        {
            if (canvas == null) return;
            var game = Singleton<GameManager>.Instance;
            bool show = view != null && game != null && !game.inMenu && !game.Loading && screenClear && !panel.activeSelf;
            if (workshop == null)
            {
                if (!show) return;
                workshop = Box(canvas.transform, "Workshop", Color.white, 5f);
                workshop.AddComponent<Shadow>().effectDistance = new Vector2(0, -3);
                workshop.AddComponent<Button>().onClick.AddListener(() => workshopSmall = !workshopSmall);
                var picture = new GameObject("Picture", typeof(RawImage));
                picture.transform.SetParent(workshop.transform, false);
                workshopPicture = picture.GetComponent<RawImage>();
                workshopPicture.raycastTarget = false;
                Place(picture, new Vector2(0.5f, 0f), new Vector2(0, 10), new Vector2(500, 312));
                workshopTitle = Text(workshop.transform, "", 24, Ink, TextAlignmentOptions.Left);
                Place(workshopTitle.gameObject, new Vector2(0f, 1f), new Vector2(18, -8), new Vector2(480, 36));
            }
            if (workshop.activeSelf != show) workshop.SetActive(show);
            if (!show) return;
            workshopPicture.texture = view.Picture;
            workshopPicture.gameObject.SetActive(!workshopSmall);
            workshopTitle.text = (workshopSmall ? "+ " : "") + Plain(name) + "'s workshop  <color=#737373>" + view.Parts + " parts</color>";
            // Right side, middle: the hangar keeps its tools in the corners and along the top and bottom.
            Place(workshop, new Vector2(1f, 0.5f), new Vector2(-24, 0), new Vector2(520, workshopSmall ? 52 : 374));
        }

        readonly List<GameObject> mapMarkers = new List<GameObject>();

        /// <summary>Puts every player flying on your map, like the game's own plane icon.</summary>
        public void DrawMapMarkers()
        {
            if (canvas == null) return;
            // The map belongs to the flight scene, so its markers go when that scene does.
            mapMarkers.RemoveAll(m => m == null);
            int used = 0;
            var map = Singleton<Map>.Instance;
            if (map != null && map.gameObject.activeInHierarchy && map.playerIcon != null && map.mapTransform != null && LocalPlane.Flying)
            {
                float pad = map.playerIconPadding;
                var rect = map.mapTransform.rect;
                foreach (var (name, position, forward) in mod.MapPlanes())
                {
                    if (used == mapMarkers.Count) mapMarkers.Add(NewMapMarker(map));
                    var marker = mapMarkers[used++];
                    marker.SetActive(true);
                    var at = map.GetInterpolator(position);
                    at.x = Mathf.Clamp(at.x, pad, 1f - pad);
                    at.y = Mathf.Clamp(at.y, pad, 1f - pad);
                    marker.transform.position = map.mapTransform.TransformPoint(new Vector3(Mathf.LerpUnclamped(rect.xMin, rect.xMax, at.x), Mathf.LerpUnclamped(rect.yMin, rect.yMax, at.y), 0f));
                    marker.transform.SetAsLastSibling();
                    var flat = forward; flat.y = 0f;
                    marker.transform.GetChild(0).eulerAngles = new Vector3(0f, 0f, -Vector3.SignedAngle(Vector3.forward, flat, Vector3.up));
                    marker.transform.GetChild(1).GetComponent<TextMeshProUGUI>().text = Plain(name);
                }
            }
            for (int i = used; i < mapMarkers.Count; i++) mapMarkers[i].SetActive(false);
        }

        GameObject NewMapMarker(Map map)
        {
            var root = new GameObject("MultiplayerMapMarker", typeof(RectTransform));
            root.transform.SetParent(map.playerIcon.parent, false);
            var icon = UnityEngine.Object.Instantiate(map.playerIcon.gameObject, root.transform);
            icon.transform.localPosition = Vector3.zero;
            icon.transform.localScale = map.playerIcon.localScale;
            foreach (var g in icon.GetComponentsInChildren<Graphic>(true))
            {
                g.color = new Color(0.3f, 0.85f, 0.4f, g.color.a);
                g.raycastTarget = false;
            }
            var label = Text(root.transform, "", 22, Color.white, TextAlignmentOptions.Center);
            label.richText = true;
            label.rectTransform.anchoredPosition = new Vector2(0f, -34f);
            label.rectTransform.sizeDelta = new Vector2(300f, 30f);
            label.fontSharedMaterial = OutlinedText();
            return root;
        }

        public void DrawTags()
        {
            if (canvas == null) return;
            int used = 0;
            var cam = FlightCamera();
            if (cam != null && screenClear)
                foreach (var (name, position) in mod.VisiblePlanes())
                {
                    if (used == tags.Count) tags.Add(NewTag());
                    var label = tags[used++];
                    label.gameObject.SetActive(true);
                    label.text = $"{Plain(name)}\n<size=75%>{Multiplayer.Distance(Vector3.Distance(cam.transform.position, position))}</size>";
                    var p = cam.WorldToScreenPoint(position + Vector3.up * 3f);
                    if (p.z < 0f) { p.x = Screen.width - p.x; p.y = 0f; }
                    // Off-screen planes stay pinned to the edge, pointing the way.
                    float m = Screen.height * 0.06f;
                    label.transform.position = new Vector3(Mathf.Clamp(p.x, m * 1.5f, Screen.width - m * 1.5f), Mathf.Clamp(p.y, m, Screen.height - m), 0f);
                }
            for (int i = used; i < tags.Count; i++) tags[i].gameObject.SetActive(false);
        }

        // Camera.main is a leftover camera at the world origin, so take the one following the plane.
        static Camera FlightCamera()
        {
            if (!LocalPlane.Flying) return null;
            var plane = Singleton<PlaneContainer>.Instance.transform.position;
            Camera best = null;
            float nearest = float.MaxValue;
            foreach (var c in Camera.allCameras)
            {
                if (c.targetTexture != null || !c.CompareTag("MainCamera")) continue;
                float d = (c.transform.position - plane).sqrMagnitude;
                if (d < nearest) { nearest = d; best = c; }
            }
            return best;
        }

        bool Build()
        {
            var sprites = Resources.FindObjectsOfTypeAll<Sprite>();
            rounded = sprites.FirstOrDefault(s => s.name == "RoundedCorners");
            circle = sprites.FirstOrDefault(s => s.name == "CircleSprite");
            font = Resources.FindObjectsOfTypeAll<TMP_FontAsset>().FirstOrDefault(f => f.name == "Alatsi-Regular SDF");
            if (rounded == null || font == null) return false;

            canvas = new GameObject("Multiplayer Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            UnityEngine.Object.DontDestroyOnLoad(canvas);
            var c = canvas.GetComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = 21000; // above the pause menu, below the screen fader
            var scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(2560, 1440);
            scaler.matchWidthOrHeight = 0.5f;

            BuildPanel();
            BuildPopups();
            panel.SetActive(false);
            return true;
        }

        void BuildPanel()
        {
            dim = new GameObject("Dim", typeof(Image));
            dim.transform.SetParent(canvas.transform, false);
            dim.GetComponent<Image>().color = new Color(0, 0, 0, 0.45f);
            var d = (RectTransform)dim.transform;
            d.anchorMin = Vector2.zero; d.anchorMax = Vector2.one; d.sizeDelta = Vector2.zero;

            panel = Box(canvas.transform, "Multiplayer Panel", Color.white, 4f);
            Place(panel, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(560, 0));
            var shadow = panel.AddComponent<Shadow>();
            shadow.effectDistance = new Vector2(3, -5);
            shadow.effectColor = new Color(0, 0, 0, 0.35f);
            var column = panel.AddComponent<VerticalLayoutGroup>();
            column.padding = new RectOffset(24, 24, 20, 24);
            column.spacing = 12;
            column.childForceExpandHeight = false;
            column.childControlHeight = column.childControlWidth = true;
            panel.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            Text(panel.transform, "Multiplayer", 44, Ink, TextAlignmentOptions.Center);
            Text(panel.transform, "Version " + Plugin.Version + "   ·   " + mod.MenuKey + " opens this window", 20, Faint, TextAlignmentOptions.Center);

            var status = CardBox(panel.transform, "Status");
            Row(status, 14, new RectOffset(18, 18, 14, 14));
            panelDot = Dot(status.transform);
            statusText = Text(status.transform, "", 25, Ink, TextAlignmentOptions.Left);
            statusText.textWrappingMode = TextWrappingModes.Normal;
            statusText.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;

            playersCard = CardBox(panel.transform, "Players");
            var players = playersCard.AddComponent<VerticalLayoutGroup>();
            players.padding = new RectOffset(18, 18, 10, 10);
            players.spacing = 4;
            for (int i = 0; i < MaxRows + 1; i++)
            {
                var row = new GameObject("Player", typeof(RectTransform));
                row.transform.SetParent(playersCard.transform, false);
                Row(row, 10, new RectOffset());
                var name = Text(row.transform, "", 26, Ink, TextAlignmentOptions.Left);
                name.overflowMode = TextOverflowModes.Ellipsis;
                name.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
                rows.Add((row, name, Text(row.transform, "", 24, Faint, TextAlignmentOptions.Right)));
            }

            missionsCard = CardBox(panel.transform, "Missions");
            var missions = missionsCard.AddComponent<VerticalLayoutGroup>();
            missions.padding = new RectOffset(18, 18, 12, 12);
            missions.childControlHeight = missions.childControlWidth = true;
            missionsText = Text(missionsCard.transform, "", 23, Ink, TextAlignmentOptions.Left);
            missionsText.textWrappingMode = TextWrappingModes.Normal;

            hostButton = Button(panel.transform, "Host a game", Orange, mod.Steam.Host, out _);

            savesCard = CardBox(panel.transform, "Saves");
            var saves = savesCard.AddComponent<VerticalLayoutGroup>();
            saves.padding = new RectOffset(14, 14, 12, 14);
            saves.spacing = 8;
            saves.childForceExpandHeight = false;
            saves.childControlHeight = saves.childControlWidth = true;
            savesTitle = Text(savesCard.transform, "Choose a save", 24, Faint, TextAlignmentOptions.Left);
            for (int i = 0; i < 6; i++)
            {
                int index = i;
                var b = Button(savesCard.transform, "", Color.white, () =>
                {
                    var list = SharedSave.RecentSaves();
                    if (index < list.Count) mod.Shared.Choose(list[index].name);
                }, out var label);
                b.GetComponent<LayoutElement>().preferredHeight = 50;
                label.fontSize = 25;
                saveButtons.Add((b, b.GetComponent<Image>(), label));
            }
            startButton = Button(panel.transform, "Play", Orange, () => { mod.Shared.Start(); }, out startText);

            inviteButton = Button(panel.transform, "Invite friends", Grey, mod.Steam.Invite, out _);
            shareButton = Button(panel.transform, "", Grey, () =>
            {
                if (mod.Shared.State != SharedSave.Role.None) mod.Shared.Stop();
                else mod.Shared.Share();
            }, out shareText);
            leave = Button(panel.transform, "Leave lobby", Grey, mod.Steam.Leave, out _);

            help = Text(panel.transform, "", 21, Faint, TextAlignmentOptions.Center);
            help.textWrappingMode = TextWrappingModes.Normal;
            Button(panel.transform, "Close", Grey, () => panel.SetActive(false), out _);
        }

        void BuildPopups()
        {
            toast = Box(canvas.transform, "Toast", Color.white, 5f);
            // Bottom centre is free in the hangar and in flight; the game puts its own tips and radio at the top.
            Place(toast, new Vector2(0.5f, 0f), new Vector2(0, 24), new Vector2(0, 48));
            Row(toast, 0, new RectOffset(24, 24, 0, 0));
            toast.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            toastText = Text(toast.transform, "", 24, Ink, TextAlignmentOptions.Center);
            toastText.richText = false;

            updateBox = Box(canvas.transform, "Update", Color.white, 5f);
            Place(updateBox, new Vector2(0.5f, 0.5f), new Vector2(0, 0), new Vector2(520, 0));
            var updateColumn = updateBox.AddComponent<VerticalLayoutGroup>();
            updateColumn.padding = new RectOffset(24, 24, 20, 22);
            updateColumn.spacing = 12;
            updateColumn.childForceExpandHeight = false;
            updateColumn.childControlHeight = updateColumn.childControlWidth = true;
            updateBox.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var updateShadow = updateBox.AddComponent<Shadow>();
            updateShadow.effectDistance = new Vector2(3, -5);
            updateShadow.effectColor = new Color(0, 0, 0, 0.35f);
            Text(updateBox.transform, "Update", 36, Ink, TextAlignmentOptions.Center);
            updateText = Text(updateBox.transform, "", 25, Ink, TextAlignmentOptions.Center);
            updateText.textWrappingMode = TextWrappingModes.Normal;
            updateYes = Button(updateBox.transform, "Update now", Orange, () =>
            {
                if (updateStep != UpdateStep.Offered) { updateStep = UpdateStep.None; return; }
                updateStep = UpdateStep.Downloading;
                mod.DownloadUpdate(updateVersion, ok => updateStep = ok ? UpdateStep.Ready : UpdateStep.Failed);
            }, out updateYesText);
            updateNo = Button(updateBox.transform, "Later", Grey, () => updateStep = UpdateStep.None, out _);
            updateBox.SetActive(false);

            invite = Box(canvas.transform, "Invite", Color.white, 5f);
            Place(invite, new Vector2(0.5f, 0f), new Vector2(0, 90), new Vector2(480, 0));
            var column = invite.AddComponent<VerticalLayoutGroup>();
            column.padding = new RectOffset(20, 20, 16, 20);
            column.spacing = 12;
            invite.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            inviteText = Text(invite.transform, "", 26, Ink, TextAlignmentOptions.Center);
            inviteText.richText = false;
            Button(invite.transform, "Join", Orange, () => mod.Steam.Join(mod.Steam.PendingInvite.Value.Id), out _);
            Button(invite.transform, "Ignore", Grey, mod.Steam.IgnoreInvite, out _);
            Button(invite.transform, "Mute this player", Grey, mod.Steam.MuteInviter, out _);
        }

        TextMeshProUGUI NewTag()
        {
            var t = Text(canvas.transform, "", 28, Color.white, TextAlignmentOptions.Center);
            t.transform.SetAsFirstSibling();
            t.raycastTarget = false;
            t.rectTransform.sizeDelta = new Vector2(400, 80);
            var shadow = t.gameObject.AddComponent<Shadow>();
            shadow.effectDistance = new Vector2(0, -2);
            t.fontSharedMaterial = OutlinedText();
            return t;
        }

        Material outlined;
        Material OutlinedText()
        {
            if (outlined != null) return outlined;
            outlined = new Material(font.material);
            outlined.EnableKeyword("OUTLINE_ON");
            outlined.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.2f);
            outlined.SetColor(ShaderUtilities.ID_OutlineColor, new Color(0.1f, 0.1f, 0.1f, 1f));
            return outlined;
        }

        // The title screen: a copy of the game's own Options button, placed under Play.
        void AddMainMenuButton()
        {
            if (menuButton != null) return;
            var menu = UnityEngine.Object.FindFirstObjectByType<MainMenu>();
            var options = menu != null && menu.mainMenu != null ? menu.mainMenu.transform.Find("Options") : null;
            if (options == null) return;
            menuButton = Copy(options.gameObject, "Multiplayer");
            menuButton.transform.SetSiblingIndex(options.GetSiblingIndex());
            var rect = (RectTransform)menu.mainMenu.transform;
            rect.sizeDelta += new Vector2(0, 90);
        }

        // The pause menu has fixed positions, so make room between Options and Quit.
        void AddPauseMenuButton()
        {
            if (pauseButton != null) return;
            var menu = Singleton<MenuDialog>.Instance;
            var dialog = menu != null && menu.menuDialog != null ? (RectTransform)menu.menuDialog.transform : null;
            var options = dialog != null ? dialog.Find("Settings") as RectTransform : null;
            var quit = dialog != null ? dialog.Find("Quit") as RectTransform : null;
            if (options == null || quit == null) return;
            const float step = 63.7f;
            pauseButton = Copy(options.gameObject, "Multiplayer");
            pauseButton.transform.SetSiblingIndex(quit.GetSiblingIndex());
            ((RectTransform)pauseButton.transform).anchoredPosition = options.anchoredPosition - new Vector2(0, step);
            dialog.sizeDelta += new Vector2(0, step);
            quit.anchoredPosition -= new Vector2(0, step / 2f);
        }

        GameObject Copy(GameObject original, string label)
        {
            var copy = UnityEngine.Object.Instantiate(original, original.transform.parent);
            copy.name = "Multiplayer";
            foreach (var l in copy.GetComponentsInChildren<TextLocaliserUI>(true)) UnityEngine.Object.DestroyImmediate(l);
            foreach (var t in copy.GetComponentsInChildren<TMP_Text>(true)) t.text = label;
            var button = copy.GetComponent<Button>();
            button.onClick = new Button.ButtonClickedEvent();
            button.onClick.AddListener(OpenLobby);
            return copy;
        }

        GameObject Box(Transform parent, string name, Color color, float corner)
        {
            var o = new GameObject(name, typeof(Image));
            o.transform.SetParent(parent, false);
            var image = o.GetComponent<Image>();
            image.sprite = rounded;
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = corner;
            image.color = color;
            return o;
        }

        // The shape sits on a child outside the layout, or its sprite size would stretch the card.
        GameObject CardBox(Transform parent, string name)
        {
            var o = new GameObject(name, typeof(RectTransform));
            o.transform.SetParent(parent, false);
            var shape = Box(o.transform, "Shape", Card, 6f);
            shape.AddComponent<LayoutElement>().ignoreLayout = true;
            var r = (RectTransform)shape.transform;
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.sizeDelta = Vector2.zero;
            return o;
        }

        static void Place(GameObject o, Vector2 anchor, Vector2 position, Vector2 size)
        {
            var r = (RectTransform)o.transform;
            r.anchorMin = r.anchorMax = r.pivot = anchor;
            r.anchoredPosition = position;
            r.sizeDelta = size;
        }

        static void Row(GameObject o, float spacing, RectOffset padding)
        {
            var row = o.AddComponent<HorizontalLayoutGroup>();
            row.spacing = spacing;
            row.padding = padding;
            row.childAlignment = TextAnchor.MiddleLeft;
            row.childForceExpandWidth = row.childForceExpandHeight = false;
            row.childControlWidth = row.childControlHeight = true;
        }

        Image Dot(Transform parent)
        {
            var o = new GameObject("Dot", typeof(Image), typeof(LayoutElement));
            o.transform.SetParent(parent, false);
            var size = o.GetComponent<LayoutElement>();
            size.minWidth = size.minHeight = size.preferredWidth = size.preferredHeight = 16;
            var image = o.GetComponent<Image>();
            image.sprite = circle;
            return image;
        }

        TextMeshProUGUI Text(Transform parent, string text, float size, Color color, TextAlignmentOptions align)
        {
            var o = new GameObject("Text", typeof(RectTransform));
            o.transform.SetParent(parent, false);
            var t = o.AddComponent<TextMeshProUGUI>();
            t.font = font;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.text = text;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.raycastTarget = false;
            return t;
        }

        GameObject Button(Transform parent, string label, Color color, Action click, out TextMeshProUGUI text)
        {
            var o = Box(parent, label, color, 6f);
            o.AddComponent<LayoutElement>().preferredHeight = 58;
            var button = o.AddComponent<Button>();
            var colors = button.colors;
            colors.highlightedColor = new Color(0.92f, 0.92f, 0.92f);
            colors.pressedColor = new Color(0.8f, 0.8f, 0.8f);
            colors.selectedColor = Color.white;
            button.colors = colors;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(() => click());
            text = Text(o.transform, label, 28, color == Orange ? Color.white : Ink, TextAlignmentOptions.Center);
            var r = text.rectTransform;
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.sizeDelta = Vector2.zero;
            return o;
        }
    }
}
