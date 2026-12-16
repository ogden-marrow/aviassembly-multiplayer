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

        GameObject canvas, panel, dim, pill, invite, toast;
        Image pillDot, panelDot;
        TextMeshProUGUI pillText, statusText, inviteText, toastText, testText, help;
        GameObject host, join, inviteButton, shareButton, copy, leave, playersCard, readyButton, pickButton;
        TextMeshProUGUI readyText, pickText;
        readonly List<(GameObject button, TextMeshProUGUI text)> saveButtons = new List<(GameObject, TextMeshProUGUI)>();
        bool picking;
        TextMeshProUGUI copyText, shareText;
        readonly List<(GameObject row, TextMeshProUGUI name, TextMeshProUGUI state)> rows = new List<(GameObject, TextMeshProUGUI, TextMeshProUGUI)>();
        readonly List<TextMeshProUGUI> tags = new List<TextMeshProUGUI>();
        GameObject menuButton, pauseButton;
        PhotoModeManager photo;
        float toastUntil, copiedUntil, nextSearch;
        bool docked;

        public GameUI(Multiplayer mod) { this.mod = mod; }

        public void Toggle() { if (panel != null) panel.SetActive(!panel.activeSelf); }
        public void Open() { if (panel != null) panel.SetActive(true); }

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
            pillDot.color = panelDot.color = color;
            pillText.text = $"{text}  <color=#8a8a8a>{mod.MenuKey}</color>";
            pill.SetActive(photo == null || photo.regularCanvas == null || photo.regularCanvas.isActiveAndEnabled);

            // The game's radio, mission popups and warnings come first.
            bool busy = GameIsTalking();
            if (busy) pill.SetActive(false);
            // A message that had to wait stays up once the way is clear.
            if (busy && toastUntil > Time.unscaledTime) toastUntil = Time.unscaledTime + 4f;
            Dock(GameManager.gameMode == GameMode.Building && Singleton<GameManager>.Instance != null && !Singleton<GameManager>.Instance.inMenu);

            toast.SetActive(!busy && Time.unscaledTime < toastUntil);
            invite.SetActive(!busy && steam.PendingInvite.HasValue);
            if (invite.activeSelf) inviteText.text = steam.PendingInviteFrom + " invited you to fly";

            if (!panel.activeSelf) { dim.SetActive(false); return; }
            var game = Singleton<GameManager>.Instance;
            dim.SetActive(game != null && game.inMenu);
            statusText.text = mod.Faulted ? "Something went wrong. Details are in BepInEx/LogOutput.log."
                : steam.Ready ? (steam.Connected ? text : steam.Status == "Not connected" ? "The mod is working. You are not in a lobby yet." : steam.Status)
                : "Steam is not connected. Start the game through Steam.";
            host.SetActive(!steam.Connected);
            join.SetActive(!steam.Connected);
            inviteButton.SetActive(steam.Connected);
            copy.SetActive(steam.Connected);
            leave.SetActive(steam.Connected);
            var shared = mod.Shared;
            bool sharing = shared.State != SharedSave.Role.None;
            shareButton.SetActive(steam.Connected && (sharing || shared.CanShare || shared.CanJoin));
            shareText.text = sharing ? "Stop sharing" : shared.CanJoin ? $"Play in {Plain(shared.Partner)}'s save" : "Start playing together";
            // The lobby: one friend picks a save, the others say they are ready, and all go in together.
            bool atTitle = game != null && game.inMenu && !game.Loading;
            bool lobby = steam.Connected && !sharing && !shared.Starting;
            readyButton.SetActive(lobby && atTitle && shared.Offer == 0);
            readyText.text = shared.Ready ? "Ready: waiting for the host (tap to cancel)" : "I'm ready, wait for the host";
            pickButton.SetActive(lobby && atTitle && shared.Offer == 0);
            pickText.text = picking ? "Cancel" : "Choose a save to play together";
            var saves = picking && lobby && atTitle ? SharedSave.RecentSaves() : new List<string>();
            for (int i = 0; i < saveButtons.Count; i++)
            {
                saveButtons[i].button.SetActive(i < saves.Count);
                if (i < saves.Count) saveButtons[i].text.text = Plain(saves[i]);
            }
            if (!lobby) picking = false;
            copyText.text = Time.unscaledTime < copiedUntil ? "Copied" : "Copy lobby code";
            testText.text = mod.Echo ? "Solo test: on" : "Solo test: off";
            help.text = mod.Echo ? "Take off and a copy of your plane flies beside you."
                : steam.Connected ? SharingHelp(shared)
                : "To join, accept a Steam invite or copy a lobby code.";

            var list = mod.Players().ToList();
            if (steam.Connected) list.Insert(0, ("You", LocalPlane.Flying ? "flying" : shared.Ready ? "ready" : "not flying"));
            playersCard.SetActive(list.Count > 0);
            for (int i = 0; i < rows.Count; i++)
            {
                rows[i].row.SetActive(i < list.Count);
                if (i >= list.Count) continue;
                rows[i].name.text = Plain(list[i].name);
                rows[i].state.text = list[i].state;
            }
        }

        static string SharingHelp(SharedSave shared)
        {
            switch (shared.State)
            {
                case SharedSave.Role.Host: return "Your save is shared. Friends who join it share your scrap, parts, map and missions, and earn what you earn. Spending is your own.";
                case SharedSave.Role.Loading: return $"Getting {Plain(shared.Partner)}'s save...";
                case SharedSave.Role.Guest: return $"You share {Plain(shared.Partner)}'s scrap, parts, map and missions, and you both earn what either earns. Spending is your own.";
            }
            if (shared.Starting) return "Loading the save to share...";
            if (shared.CanJoin) return "You get your own copy. Your saves are not touched.";
            if (shared.Offer != 0) return $"{Plain(shared.Partner)} is sharing their save. Go to the title screen to join it.";
            if (shared.CanShare) return "Start playing together: friends who are ready at the title screen join you in this save.";
            return "At the title screen: one of you chooses a save, the others tap ready, and you all go in together.";
        }

        static bool GameIsTalking()
        {
            if (!LocalPlane.Flying) return false;
            var radio = Singleton<QuestAdditionUI>.Instance;
            if (radio != null && radio.IsOpen()) return true;
            var warnings = Singleton<FlightWarningManager>.Instance;
            return warnings != null && warnings.flightWarning != null && warnings.flightWarning.gameObject.activeInHierarchy;
        }

        // The hangar has its own bar across the top, so sit at the bottom there.
        void Dock(bool bottom)
        {
            if (bottom == docked) return;
            docked = bottom;
            DockAt(pill, bottom, 14);
            DockAt(toast, bottom, 74);
            DockAt(invite, bottom, 134);
        }

        static void DockAt(GameObject o, bool bottom, float margin)
        {
            var r = (RectTransform)o.transform;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, bottom ? 0f : 1f);
            r.anchoredPosition = new Vector2(0, bottom ? margin : -margin);
        }

        // Player names are other people's text: keep TextMeshPro from reading tags in them.
        static string Plain(string name) => "<noparse>" + (name ?? "?").Replace("</noparse>", "") + "</noparse>";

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
            if (cam != null && pill.activeSelf)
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

            BuildPill();
            BuildPanel();
            BuildPopups();
            panel.SetActive(false);
            return true;
        }

        void BuildPill()
        {
            pill = Box(canvas.transform, "Status", Color.white, 5f);
            Place(pill, new Vector2(0.5f, 1f), new Vector2(0, -14), new Vector2(0, 48));
            pill.AddComponent<Button>().onClick.AddListener(Toggle);
            pill.AddComponent<Shadow>().effectDistance = new Vector2(0, -3);
            Row(pill, 12, new RectOffset(20, 20, 0, 0));
            pill.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            pillDot = Dot(pill.transform);
            pillText = Text(pill.transform, "", 24, Ink, TextAlignmentOptions.Left);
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

            host = Button(panel.transform, "Host a game", Orange, mod.Steam.Host, out _);
            join = Button(panel.transform, "Join with copied code", Grey, () => mod.Steam.Join(GUIUtility.systemCopyBuffer), out _);
            inviteButton = Button(panel.transform, "Invite friends", Orange, mod.Steam.Invite, out _);
            shareButton = Button(panel.transform, "Share my save", Grey, () =>
            {
                if (mod.Shared.State != SharedSave.Role.None) mod.Shared.Stop();
                else if (mod.Shared.CanJoin) mod.Shared.Join();
                else mod.Shared.Share();
            }, out shareText);
            readyButton = Button(panel.transform, "", Orange, () => mod.Shared.SetReady(!mod.Shared.Ready), out readyText);
            pickButton = Button(panel.transform, "", Grey, () => picking = !picking, out pickText);
            for (int i = 0; i < 6; i++)
            {
                var b = Button(panel.transform, "", Grey, () => { }, out var t);
                int index = i;
                b.GetComponent<Button>().onClick.AddListener(() =>
                {
                    var list = SharedSave.RecentSaves();
                    if (index >= list.Count) return;
                    picking = false;
                    panel.SetActive(false);
                    mod.Shared.StartWith(list[index]);
                });
                saveButtons.Add((b, t));
            }
            copy = Button(panel.transform, "Copy lobby code", Grey, () =>
            {
                GUIUtility.systemCopyBuffer = mod.Steam.Code;
                copiedUntil = Time.unscaledTime + 2f;
            }, out copyText);
            leave = Button(panel.transform, "Leave lobby", Grey, mod.Steam.Leave, out _);
            Button(panel.transform, "", Grey, () => mod.Echo = !mod.Echo, out testText);

            help = Text(panel.transform, "", 21, Faint, TextAlignmentOptions.Center);
            help.textWrappingMode = TextWrappingModes.Normal;
            Button(panel.transform, "Close", Grey, () => panel.SetActive(false), out _);
        }

        void BuildPopups()
        {
            toast = Box(canvas.transform, "Toast", Color.white, 5f);
            Place(toast, new Vector2(0.5f, 1f), new Vector2(0, -74), new Vector2(0, 48));
            Row(toast, 0, new RectOffset(24, 24, 0, 0));
            toast.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            toastText = Text(toast.transform, "", 24, Ink, TextAlignmentOptions.Center);
            toastText.richText = false;

            invite = Box(canvas.transform, "Invite", Color.white, 5f);
            Place(invite, new Vector2(0.5f, 1f), new Vector2(0, -134), new Vector2(480, 0));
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
            button.onClick.AddListener(Open);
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
