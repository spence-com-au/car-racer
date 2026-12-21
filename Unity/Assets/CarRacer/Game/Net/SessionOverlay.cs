using System.Text;
using CarRacer.Core.Arena;
using CarRacer.Core.Art;
using CarRacer.Core.Audio;
using CarRacer.Core.Discovery;
using CarRacer.Core.Items;
using CarRacer.Core.Net;
using CarRacer.Core.Race;
using CarRacer.Core.Session;
using CarRacer.Core.Track;
using CarRacer.Game.Driving;
using CarRacer.Game.Menu;
using CarRacer.Game.Platform;
using CarRacer.Game.Ui;
using UnityEngine;
using UnityEngine.UIElements;

namespace CarRacer.Game.Net
{
    /// <summary>
    /// The session screens drawn over the track (design doc §6, §11), on a UI Toolkit layer: the lobby (tabs for the
    /// players, the event and its rules, with Start or Ready under them, and the car picker; the room leader's settings
    /// go to the host as commands, design doc §2.3), the countdown, the race HUD (position and lap, or lives and who is
    /// left in an arena, and the item slot, or in Tag who is It there and a pop-up for each tag) and the results with a
    /// rematch or the cup table. The lobby and results are rebuilt only when what they show changes; the race HUD's
    /// text is updated every frame.
    /// </summary>
    public sealed class SessionOverlay : MonoBehaviour
    {
        /// <summary>How long a Monster Jam score ("Big air! +12") stays up.</summary>
        public const float StuntPopupSeconds = 1.5f;

        /// <summary>How long a tag ("Tagged Sam!") stays up.</summary>
        public const float TagPopupSeconds = 2f;

        private static readonly Color ItColour = new Color(1f, 0.3f, 0.25f);

        /// <summary>How much lower the race status sits in the top-left corner, clear of the status line.</summary>
        public const float LeftCornerDrop = 16f;

        /// <summary>A session that has ended (host gone, connection lost) shows why, then goes back to the menu after this long.</summary>
        public const float EndedReturnSeconds = 4f;

        /// <summary>How often the host's own addresses are re-read, in case Wi-Fi or the hotspot comes up (or changes) after the lobby opens.</summary>
        private const float AddressRefreshSeconds = 3f;

        /// <summary>The lobby's tabs (design doc §11).</summary>
        private enum LobbyTab
        {
            Players,
            Event,
            Rules,
        }

        private static string[] _trackNames;

        private readonly StringBuilder _signature = new StringBuilder();
        private NetworkSession _session;
        private NetworkedCars _cars;
        private CupPanel _cup;
        private TvCastPanel _tv;
        private string _hostAddresses = string.Empty;
        private string _joinLink;
        private Texture2D _joinQr;
        private float _nextAddressRefresh;

        private UiRoot _layer;
        private Label _status;
        private Label _banner;
        private Label _stunt;
        private string _stuntText;
        private float _stuntUntil;

        /// <summary>Who was It when the tags were last looked at, to pop up the next tag.</summary>
        private byte _shownIt = HostSession.NoPlayer;
        private Label _countdown;
        private VisualElement _view;
        private ScrollView _lobbyScroll;
        private LobbyTab _lobbyTab;
        private VisualElement _raceHud;
        private Label _corner1;
        private Label _corner2;
        private Label _corner3;
        private Label _itemSlot;
        private Label _cupCountdown;
        private string _shownView;
        private bool _hudLeftHanded;

        /// <param name="host">The host's lobby, on the host; null on a guest.</param>
        public void Initialise(NetworkSession session, NetworkedCars cars, HostLobby host)
        {
            _session = session;
            _cars = cars;
            _cup = new CupPanel(session, host);
            _tv = new TvCastPanel(session);
            cars.StuntScored += text =>
            {
                _stuntText = text;
                _stuntUntil = Time.unscaledTime + StuntPopupSeconds;
            };

            _layer = UiRoot.Create(transform, "Session", order: 10);
            _layer.Restyle += Build;
            Build();
        }

        /// <summary>Makes the layer's lasting elements; the lobby and results views are filled in as they change.</summary>
        private void Build()
        {
            _layer.Safe.Clear();
            _layer.Full.Clear();
            _layer.Full.Add(_layer.Safe);

            _status = UiKit.Text(string.Empty, 20, Color.white);
            _status.style.position = Position.Absolute;
            _status.style.left = 24f;
            _status.style.top = 64f;
            _layer.Safe.Add(_status);

            _view = UiKit.Fill(new VisualElement { name = "view" });
            _layer.Safe.Add(_view);
            _shownView = null;

            BuildRaceHud();

            _countdown = Big(96, 200f, 140f);
            _layer.Full.Add(_countdown);
            _banner = Big(56, 260f, 80f);
            _layer.Full.Add(_banner);
            _stunt = Big(44, 360f, 60f);
            _stunt.style.color = UiKit.Accent;
            _layer.Full.Add(_stunt);
        }

        /// <summary>A large centred line across the screen, <paramref name="top"/> pixels down; hidden until given text.</summary>
        private static Label Big(int size, float top, float height)
        {
            var label = UiKit.Centred(UiKit.Text(string.Empty, size, Color.white, bold: true));
            label.style.position = Position.Absolute;
            label.style.left = label.style.right = 0f;
            label.style.top = top;
            label.style.height = height;
            label.style.display = DisplayStyle.None;
            return label;
        }

        /// <summary>
        /// The race HUD: up to three lines of status in the top corner opposite Look back (the top
        /// right, or the top left with left-handed controls, design doc §5) and the item slot at the
        /// top centre (§6).
        /// </summary>
        private void BuildRaceHud()
        {
            _hudLeftHanded = Accessibility.LeftHanded;
            _raceHud = UiKit.Fill(new VisualElement { name = "race HUD" });
            var corner = new VisualElement();
            corner.style.position = Position.Absolute;
            corner.style.top = _hudLeftHanded ? 84f + LeftCornerDrop : 84f;
            corner.style.width = 400f;
            if (_hudLeftHanded)
            {
                corner.style.left = 24f;
            }
            else
            {
                corner.style.right = 24f;
            }

            corner.pickingMode = PickingMode.Ignore;
            _corner1 = CornerLine();
            _corner2 = CornerLine();
            _corner3 = CornerLine();
            corner.Add(_corner1);
            corner.Add(_corner2);
            corner.Add(_corner3);
            _raceHud.Add(corner);

            var slot = UiKit.Panel();
            slot.style.position = Position.Absolute;
            slot.style.top = 16f;
            slot.style.left = Length.Percent(50);
            slot.style.marginLeft = -110f;
            slot.style.width = 220f;
            slot.style.height = 56f;
            slot.style.paddingTop = slot.style.paddingBottom = 0f;
            slot.style.justifyContent = Justify.Center;
            slot.pickingMode = PickingMode.Ignore;
            _itemSlot = UiKit.Centred(UiKit.Text("—", 34, UiKit.Muted, bold: true));
            slot.Add(_itemSlot);
            _raceHud.Add(slot);
            _raceHud.style.display = DisplayStyle.None;
            _layer.Safe.Add(_raceHud);
        }

        private Label CornerLine()
        {
            var line = UiKit.Text(string.Empty, 34, Color.white, bold: true);
            line.style.height = 44f;
            line.style.unityTextAlign = _hudLeftHanded ? TextAnchor.UpperLeft : TextAnchor.UpperRight;
            return line;
        }

        private void Update()
        {
            if (_session != null && _session.Ended && Time.realtimeSinceStartup - _session.EndedAt >= EndedReturnSeconds)
            {
                Bootstrap.ShowMainMenu(_session.Status);
                return;
            }

            if (_session == null || _layer == null)
            {
                return;
            }

            if (_hudLeftHanded != Accessibility.LeftHanded)
            {
                Build();
            }

            Set(_status, _session.Status);

            // Design doc §12: "Reconnecting…" while the host is quiet; why it ended, before going back to the menu.
            Show(_banner, _session.Ended ? _session.Status : _session.Reconnecting ? "Reconnecting…" : null);

            bool joined = _session.TryGetLocalPlayerId(out byte me);
            if (_session.Ended || !joined || _session.Race == null)
            {
                ShowView(string.Empty, null);
                _raceHud.style.display = DisplayStyle.None;
                Show(_countdown, null);
                Show(_stunt, null);
                return;
            }

            var race = _session.Race;
            PopUpTags(race, me);
            bool racing = race.Phase == RacePhase.Countdown || race.Phase == RacePhase.Racing;
            _raceHud.style.display = racing ? DisplayStyle.Flex : DisplayStyle.None;
            switch (race.Phase)
            {
                case RacePhase.Lobby:
                    Show(_countdown, null);
                    Show(_stunt, null);
                    if (_session.IsHost && Time.unscaledTime >= _nextAddressRefresh)
                    {
                        RefreshHostAddresses();
                    }

                    ShowView(LobbySignature(me), () => BuildLobby(me));
                    break;
                case RacePhase.Countdown:
                case RacePhase.Racing:
                    ShowView("race", null);
                    UpdateRace(race, me);
                    break;
                case RacePhase.Results:
                    Show(_countdown, null);
                    Show(_stunt, null);
                    var table = _cup.CurrentStandings(race);
                    ShowView(ResultsSignature(race, table), () => BuildResults(race, me, table));
                    if (table != null && _cupCountdown != null)
                    {
                        _cup.UpdateCountdown(table, _cupCountdown);
                    }

                    break;
            }
        }

        /// <summary>Rebuilds the lobby or results view with <paramref name="build"/> when its <paramref name="signature"/> changes.</summary>
        private void ShowView(string signature, System.Action build)
        {
            if (signature == _shownView)
            {
                return;
            }

            _shownView = signature;
            _view.Clear();
            _cupCountdown = null;
            build?.Invoke();
        }

        /// <summary>
        /// The lobby rebuilds whenever anyone readies up, changes car or votes; carry the scroll
        /// position over so nobody is thrown back to the top of what they had scrolled down. The offset
        /// is applied once the new list has been laid out, as until then there is nothing to scroll.
        /// </summary>
        private void KeepScroll(ScrollView scroll)
        {
            float offset = _lobbyScroll != null ? _lobbyScroll.scrollOffset.y : 0f;
            _lobbyScroll = scroll;
            if (offset <= 0f)
            {
                return;
            }

            EventCallback<GeometryChangedEvent> restore = null;
            restore = _ =>
            {
                scroll.contentContainer.UnregisterCallback(restore);
                scroll.scrollOffset = new Vector2(0f, offset);
            };
            scroll.contentContainer.RegisterCallback(restore);
        }

        /// <summary>Forces the current view to rebuild next frame, after a button changed what it shows.</summary>
        private void Changed() => _shownView = null;

        private static void Set(Label label, string text)
        {
            if (label.text != text)
            {
                label.text = text;
            }
        }

        private static void Show(Label label, string text)
        {
            label.style.display = string.IsNullOrEmpty(text) ? DisplayStyle.None : DisplayStyle.Flex;
            if (!string.IsNullOrEmpty(text))
            {
                Set(label, text);
            }
        }

        private void RefreshHostAddresses()
        {
            // For guests whose network blocks discovery (design doc §1.1).
            var addresses = HostAddress.LocalIPv4Addresses();
            _hostAddresses = addresses.Count > 0 ? "Join by IP: " + string.Join(" or ", addresses) : string.Empty;
            _nextAddressRefresh = Time.unscaledTime + AddressRefreshSeconds;
            UpdateJoinQr(addresses.Count > 0 ? JoinLink.Make(addresses[0], _session.Port) : null);
        }

        /// <summary>Everything the lobby shows, so it rebuilds only when one of these changes.</summary>
        private string LobbySignature(byte me)
        {
            _signature.Clear().Append("lobby/").Append(me).Append('/');
            foreach (var p in _session.Players)
            {
                _signature.Append(p.PlayerId).Append(p.Name).Append(p.ColourIndex).Append(p.BodyIndex)
                    .Append(p.SillyVehicle).Append(p.Ready).Append(p.IsHost).Append(p.IsBot).Append(p.TrackVote)
                    .Append('|');
            }

            var settings = _session.Settings;
            _signature.Append(_session.LeaderId).Append('/').Append(settings.Mode).Append(settings.Laps).Append(settings.Track)
                .Append(settings.BotFill).Append(settings.BotDifficulty).Append(settings.Rules.ToByte()).Append(_cup.Signature).Append(_tv.Signature)
                .Append(settings.City);
            if (_session.LeadsRoom)
            {
                _signature.Append(_hostAddresses).Append(_joinLink).Append(_session.CanStart);
            }
            else
            {
                _signature.Append(_session.GuestSide.Ready);
            }

            return _signature.ToString();
        }

        private void BuildLobby(byte me)
        {
            // The lobby list and settings on the left: as tall as they need, scrolling if that's
            // more than the space below the status line. The column marks out that space; the
            // panel shrinks to fit inside it. The tabs stay at its top and Start or Ready at its
            // bottom, so only what is between them scrolls.
            var column = new VisualElement { name = "lobby column", pickingMode = PickingMode.Ignore };
            column.style.position = Position.Absolute;
            column.style.left = 24f;
            column.style.top = 100f;
            column.style.bottom = 16f;
            column.style.width = 540f;
            column.style.alignItems = Align.FlexStart;
            var panel = UiKit.Panel(540f);
            panel.style.maxHeight = Length.Percent(100);
            panel.style.flexShrink = 1f;
            var scroll = UiKit.Scroll();
            scroll.style.flexGrow = 0f;
            scroll.style.flexShrink = 1f;
            KeepScroll(scroll);
            var content = scroll.contentContainer;
            column.Add(panel);
            _view.Add(column);

            // A guest sees the leader's choices on the Event and Rules tabs, and votes for the track on Event.
            bool leads = _session.LeadsRoom;
            panel.Add(Pinned(UiKit.EvenRow(
                Tab("Players", LobbyTab.Players),
                Tab("Event", LobbyTab.Event),
                Tab("Rules", LobbyTab.Rules))));
            panel.Add(scroll);
            switch (_lobbyTab)
            {
                case LobbyTab.Players when leads:
                    AddPlayers(content, me);
                    AddRoomInfo(content);
                    break;
                case LobbyTab.Players:
                    AddPlayers(content, me);
                    _tv.AddTo(content);
                    break;
                case LobbyTab.Event when leads:
                    AddEventSettings(content);
                    break;
                case LobbyTab.Event:
                    content.Add(UiKit.Body("Next: " + EventText.SettingsSummary(_session.Settings)));
                    AddTrackVote(content, me);
                    break;
                case LobbyTab.Rules:
                    AddRules(content);
                    break;
            }

            panel.Add(Pinned(leads ? StartButtons() : ReadyButton()));

            // On the right: this phone's car picker. It stands over the middle of the screen, so it is kept short for
            // this phone's car to show below it; the host's QR code goes in the list instead (`AddJoinInfo`).
            var side = new VisualElement();
            side.style.position = Position.Absolute;
            side.style.left = 584f;
            side.style.top = 100f;
            side.style.width = 248f;
            side.pickingMode = PickingMode.Ignore;
            AddCarPicker(side, me);
            _view.Add(side);
        }

        /// <summary>Keeps <paramref name="element"/> full height when the lobby panel shrinks to fit.</summary>
        private static VisualElement Pinned(VisualElement element)
        {
            element.style.flexShrink = 0f;
            return element;
        }

        /// <summary>A lobby tab; choosing one shows it from its top.</summary>
        private Button Tab(string label, LobbyTab tab) => UiKit.Tab(label, tab == _lobbyTab, () =>
        {
            _lobbyTab = tab;
            _lobbyScroll = null;
            Changed();
        });

        /// <summary>Everyone in the lobby, with their colour and whether they are ready.</summary>
        private void AddPlayers(VisualElement content, byte me)
        {
            byte leader = _session.LeaderId;
            foreach (var player in _session.Players)
            {
                string state = EventText.LobbyState(player, leader);
                string you = player.PlayerId == me ? " (you)" : string.Empty;
                var row = UiKit.Row();
                row.Add(UiKit.Dot(CarColours.ForIndex(player.ColourIndex)));
                row.Add(UiKit.Space(8f));
                row.Add(UiKit.Body(player.Name + you));
                row.Add(UiKit.Grow());
                row.Add(UiKit.Hint(state));
                content.Add(row);
            }

            content.Add(UiKit.Space(8f));
        }

        /// <summary>Under the leader's players: the TV, how to join, what's next and the guests' track votes.</summary>
        private void AddRoomInfo(VisualElement content)
        {
            _tv.AddTo(content);
            if (_session.IsHost)
            {
                AddJoinInfo(content);
            }

            content.Add(UiKit.Hint("Next: " + EventText.SettingsSummary(_session.Settings)));
            AddVotes(content);
        }

        /// <summary>
        /// The host's QR code (scanned with a guest's camera app, it opens the game straight into joining, design doc
        /// §1.1) beside its addresses for joining by IP.
        /// </summary>
        private void AddJoinInfo(VisualElement content)
        {
            var row = UiKit.Row();
            if (_joinQr != null)
            {
                var qr = new Image { image = _joinQr, scaleMode = ScaleMode.ScaleToFit };
                qr.style.width = qr.style.height = 160f;
                qr.style.flexShrink = 0f;
                qr.pickingMode = PickingMode.Ignore;
                row.Add(qr);
                row.Add(UiKit.Space(16f));
            }

            var text = new VisualElement { pickingMode = PickingMode.Ignore };
            text.style.flexShrink = 1f;
            if (_joinQr != null)
            {
                text.Add(UiKit.Hint("Scan to join"));
            }

            if (_hostAddresses.Length > 0)
            {
                text.Add(UiKit.Hint(_hostAddresses));
            }

            row.Add(text);
            content.Add(row);
        }

        /// <summary>The leader's Event tab: a single event or a cup, what and where to play, and the bots.</summary>
        private void AddEventSettings(VisualElement content)
        {
            _cup.AddLobbyChoice(content);
            if (_session.Settings.CupChosen)
            {
                var laps = UiKit.Row();
                AddLaps(laps);
                content.Add(laps);
            }
            else
            {
                AddSingleEventSettings(content);
            }

            AddBotSettings(content);
        }

        /// <summary>The room leader's Start (design doc §2.3, §11); alone, it's a practice race.</summary>
        private VisualElement StartButtons()
        {
            var buttons = new VisualElement { pickingMode = PickingMode.Ignore };
            var settings = _session.Settings;
            bool canStart = _session.CanStart;
            if (settings.CupChosen)
            {
                _cup.AddStartButtons(buttons, canStart);
            }
            else
            {
                string label = canStart
                    ? $"Start {EventText.ModeName(settings.Mode)}"
                    : "Waiting for everyone to be ready";
                buttons.Add(UiKit.Enabled(UiKit.Button(label, () =>
                {
                    if (_session.CanStart)
                    {
                        _session.Command(LobbyCommand.Start);
                    }
                }, primary: true), canStart));
            }

            return buttons;
        }

        /// <summary>A guest's Ready, and what it waits for.</summary>
        private VisualElement ReadyButton()
        {
            var buttons = new VisualElement { pickingMode = PickingMode.Ignore };
            bool ready = _session.GuestSide.Ready;
            buttons.Add(UiKit.Button(ready ? "Not ready" : "Ready", () =>
            {
                _session.GuestSide.SetReady(!_session.GuestSide.Ready);
                Changed();
            }, primary: !ready));
            buttons.Add(UiKit.Hint(ready ? "Waiting for the race to start." : "Drive around, then tap Ready."));
            return buttons;
        }

        /// <summary>
        /// Changing car without leaving the lobby (design doc §11): arrows through the bodies, or with the silly
        /// vehicles out, through them and then the bodies, and a swatch per colour. Colours other players have are
        /// drawn small and can't be picked. The car changes once the host's roster comes back with it.
        /// </summary>
        private void AddCarPicker(VisualElement side, byte me)
        {
            if (!_session.TryFindPlayer(me, out var mine))
            {
                return;
            }

            const int perRow = 4;
            var panel = UiKit.Panel();
            panel.Add(UiKit.Hint("Your car"));
            var car = new CarChoice(mine.BodyIndex, mine.ColourIndex, mine.SillyVehicle);
            bool silly = _session.Settings.Rules.SillyVehicles;
            var body = SillyVehicles.BodyFor(car.Body, car.SillyVehicle, silly);
            panel.Add(UiKit.Text(CarModels.DisplayName(body), 20, Color.white));
            panel.Add(CarStatsView.Build(body.Stats, compact: true));
            panel.Add(UiKit.EvenRow(
                UiKit.Button("<", () => _session.ChangeCar(car.Step(-1, silly))),
                UiKit.Button(">", () => _session.ChangeCar(car.Step(1, silly)))));
            for (int row = 0; row * perRow < LobbyRoster.ColourCount; row++)
            {
                var swatches = UiKit.Row();
                for (int i = row * perRow; i < Mathf.Min(LobbyRoster.ColourCount, (row + 1) * perRow); i++)
                {
                    byte colour = (byte)i;
                    bool chosen = i == mine.ColourIndex;
                    bool taken = !chosen && ColourTaken(colour, me);
                    var recoloured = new CarChoice(car.Body, colour, car.SillyVehicle);
                    swatches.Add(UiKit.Swatch(
                        CarColours.ForIndex(i), chosen, taken, () => _session.ChangeCar(recoloured), size: 44f));
                }

                panel.Add(swatches);
            }

            side.Add(panel);
        }

        private bool ColourTaken(byte colour, byte me)
        {
            foreach (var p in _session.Players)
            {
                if (p.PlayerId != me && p.ColourIndex == colour)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The leader's settings for a single event: mode, laps and track, or Tag's city.</summary>
        private void AddSingleEventSettings(VisualElement panel)
        {
            var settings = _session.Settings;
            void Change(System.Func<LobbySettings, LobbySettings> edit) => _session.ChangeSettings(edit(_session.Settings));

            var row = UiKit.Row();
            var mode = UiKit.Button(EventText.ModeName(settings.Mode), () => Change(s =>
            {
                s.Mode = LobbySettings.NextMode(s.Mode);
                return s;
            }));

            // As wide as the longest mode name needs, at any text size; the hint beside it wraps instead.
            mode.style.minWidth = 190f;
            mode.style.flexShrink = 0f;

            row.Add(mode);
            row.Add(UiKit.Space(12f));
            if (settings.Mode == GameMode.Race)
            {
                AddLaps(row);
            }
            else
            {
                var hint = UiKit.Hint(
                    settings.Mode == GameMode.Monster ? "Monster trucks: big air and crushes score"
                    : settings.Mode == GameMode.Tag ? "Bump a car to make it It. Least time as It after 3 minutes wins."
                    : settings.Mode == GameMode.ReverseTag ? "Bump It to take it. Most time as It after 3 minutes wins."
                    : $"{BattleRules.StartingLives} lives, items only");
                hint.style.flexShrink = 1f;
                row.Add(hint);
            }

            panel.Add(row);
            if (TagRules.IsTag(settings.Mode))
            {
                string city = CityCatalog.Layouts[CityCatalog.Clamp(settings.City)].Name;
                panel.Add(UiKit.Button("City: " + city, () => Change(s =>
                {
                    s.City = (s.City + 1) % CityCatalog.Count;
                    return s;
                })));
            }

            if (settings.Mode != GameMode.Race)
            {
                return;
            }

            // The leader picks the track (design doc §11); everyone moves to it as soon as it is picked.
            panel.Add(UiKit.Button("Track: " + TrackCatalog.Layouts[settings.Track].Definition.DisplayName, () => Change(s =>
            {
                s.Track = (s.Track + 1) % TrackCatalog.Count;
                return s;
            })));
        }

        /// <summary>
        /// The guests' track votes for a single race, on the leader's Players tab. Votes only suggest; the leader
        /// can go with them in one tap, or not.
        /// </summary>
        private void AddVotes(VisualElement panel)
        {
            var settings = _session.Settings;
            if (settings.CupChosen || settings.Mode != GameMode.Race)
            {
                return;
            }

            var votes = TrackVotes.Count(_session.Players, TrackCatalog.Count);
            string summary = TrackVotes.Summary(votes, TrackNames());
            if (summary.Length == 0)
            {
                return;
            }

            var voteRow = UiKit.Row();
            var count = UiKit.Hint("Votes: " + summary);
            count.style.flexShrink = 1f;
            count.style.flexGrow = 1f;
            voteRow.Add(count);
            int leader = TrackVotes.Leader(votes, settings.Track);
            if (leader != settings.Track)
            {
                var go = UiKit.Button("Go with it", () =>
                {
                    var next = _session.Settings;
                    next.Track = leader;
                    _session.ChangeSettings(next);
                });
                go.style.width = 180f;
                voteRow.Add(go);
            }

            panel.Add(voteRow);
        }

        /// <summary>The leader's laps, for a single race or every race of a cup, with fewer and more buttons.</summary>
        private void AddLaps(VisualElement row)
        {
            void Change(int count)
            {
                var next = _session.Settings;
                next.Laps = Mathf.Clamp(count, 1, LobbySettings.MaxLaps);
                _session.ChangeSettings(next);
            }

            var label = UiKit.Body($"Laps: {_session.Settings.Laps}");
            label.style.width = 130f;
            row.Add(label);
            var fewer = UiKit.Button("-", () => Change(_session.Settings.Laps - 1));
            fewer.style.width = 80f;
            row.Add(fewer);
            row.Add(UiKit.Space(8f));
            var more = UiKit.Button("+", () => Change(_session.Settings.Laps + 1));
            more.style.width = 80f;
            row.Add(more);
        }

        /// <summary>
        /// A guest's vote for the next race's track (design doc §11): tap to step through the tracks
        /// and back to no vote. The host sees the count and still decides.
        /// </summary>
        private void AddTrackVote(VisualElement panel, byte me)
        {
            if (!_session.TryFindPlayer(me, out var mine))
            {
                return;
            }

            bool voted = mine.TrackVote < TrackCatalog.Count;
            string label = voted ? "My vote: " + TrackCatalog.Layouts[mine.TrackVote].Definition.DisplayName : "Vote for a track";
            panel.Add(UiKit.Button(label, () =>
            {
                int next = voted ? mine.TrackVote + 1 : 0;
                _session.VoteTrack(next < TrackCatalog.Count ? (byte)next : VoteTrackMessage.NoVote);
            }));

            string summary = TrackVotes.Summary(TrackVotes.Count(_session.Players, TrackCatalog.Count), TrackNames());
            panel.Add(UiKit.Hint(summary.Length > 0 ? "Votes: " + summary : "The host picks the track; votes help them decide."));
        }

        /// <summary>The bot fill and difficulty (design doc §9), remembered on the host between sessions.</summary>
        private void AddBotSettings(VisualElement panel)
        {
            var settings = _session.Settings;
            var fill = UiKit.Button(settings.BotFill == 0 ? "Bots: off" : $"Bots: fill to {settings.BotFill}", () =>
            {
                var next = _session.Settings;
                next.BotFill = LobbySettings.BotFills[(System.Array.IndexOf(LobbySettings.BotFills, next.BotFill) + 1) % LobbySettings.BotFills.Length];
                _session.ChangeSettings(next);
            });
            var difficulty = UiKit.Enabled(UiKit.Button(EventText.DifficultyName(settings.BotDifficulty), () =>
            {
                var next = _session.Settings;
                if (next.BotFill == 0)
                {
                    return;
                }

                next.BotDifficulty = LobbySettings.NextDifficulty(next.BotDifficulty);
                _session.ChangeSettings(next);
            }), settings.BotFill > 0);
            panel.Add(UiKit.EvenRow(fill, difficulty));
        }

        /// <summary>
        /// The rules for the next event (design doc §11, host controls): damage, pit stops, items and car stats, then
        /// the silly ones under them, remembered on the host between sessions. Each is a toggle for the room leader
        /// and the same words for a guest. Battle always has items, so its rule says so and can't be changed, and
        /// Monster Jam has none, so its lobby leaves the rule out.
        /// </summary>
        private void AddRules(VisualElement panel)
        {
            var settings = _session.Settings;
            var rules = settings.Rules;
            void Choose(EventRules next)
            {
                var changed = _session.Settings;
                changed.Rules = next;
                _session.ChangeSettings(changed);
            }

            // Two or three to a row in the lobby panel, so smaller text than a full-width button.
            VisualElement Rule(string text, System.Action toggle)
            {
                if (!_session.LeadsRoom)
                {
                    return UiKit.Text(text, 21, Color.white);
                }

                var button = UiKit.Button(text, toggle);
                button.style.fontSize = Accessibility.Text(21);
                button.style.paddingLeft = button.style.paddingRight = 6f;
                return button;
            }

            bool battle = !settings.CupChosen && settings.Mode == GameMode.Battle;
            var damage = Rule(rules.Damage ? "Damage: on" : "Damage: off", () => Choose(rules.WithDamage(!rules.Damage)));
            var pits = Rule(rules.Pits ? "Pit stops: on" : "Pit stops: off", () => Choose(rules.WithPits(!rules.Pits)));
            var items = UiKit.Enabled(Rule(battle ? "Items: always" : rules.Items ? "Items: on" : "Items: off", () =>
            {
                if (!battle)
                {
                    Choose(rules.WithItems(!rules.Items));
                }
            }), !battle);
            var stats = Rule(rules.CarStats ? "Car stats: on" : "Car stats: off", () => Choose(rules.WithCarStats(!rules.CarStats)));
            var ramps = Rule(
                rules.RampsAndBoosts ? "Ramps: on" : "Ramps: off",
                () => Choose(rules.WithRampsAndBoosts(!rules.RampsAndBoosts)));
            var gorillas = Rule(
                rules.Gorillas ? "Gorillas: on" : "Gorillas: off", () => Choose(rules.WithGorillas(!rules.Gorillas)));
            var vehicles = Rule(
                rules.SillyVehicles ? "Vehicles: on" : "Vehicles: off",
                () => Choose(rules.WithSillyVehicles(!rules.SillyVehicles)));

            panel.Add(UiKit.EvenRow(damage, pits));
            bool noItems = !settings.CupChosen && !EventRules.ModeHasItems(settings.Mode);
            panel.Add(noItems ? UiKit.EvenRow(stats) : UiKit.EvenRow(items, stats));
            panel.Add(UiKit.Hint(
                "Damage only counts in races. With pit stops on, it only mends in the pit lane, by the start line. "
                + "Car stats off makes every car drive the same."));
            panel.Add(UiKit.EvenRow(ramps, gorillas, vehicles));
            panel.Add(UiKit.Hint(
                "Ramps adds jumps and boost pads to race tracks; gorillas beside them smash hammers down on the road. "
                + "Vehicles swaps every car for a golf buggy, army tank, semi trailer, toilet or bus: change car to "
                + "change yours. "
                + "Try them here first."));
        }

        private static string[] TrackNames()
        {
            if (_trackNames == null)
            {
                _trackNames = new string[TrackCatalog.Count];
                for (int i = 0; i < _trackNames.Length; i++)
                {
                    _trackNames[i] = TrackCatalog.Layouts[i].Definition.DisplayName;
                }
            }

            return _trackNames;
        }

        private void UpdateJoinQr(string link)
        {
            if (link == _joinLink)
            {
                return;
            }

            _joinLink = link;
            if (_joinQr != null)
            {
                Destroy(_joinQr);
                _joinQr = null;
            }

            if (link != null)
            {
                _joinQr = QrTexture.Build(link);
            }
        }

        private void OnDestroy()
        {
            if (_joinQr != null)
            {
                Destroy(_joinQr);
            }
        }

        /// <summary>The countdown, then the race or arena status and the item slot, refreshed every frame.</summary>
        private void UpdateRace(IRaceView race, byte me)
        {
            long msToGo = race.StartAtLocalMs - NetworkSession.NowMs;
            Show(_countdown, EventText.Countdown(race.Phase, msToGo));
            Show(_stunt, Time.unscaledTime < _stuntUntil ? _stuntText : null);
            var (corner1, corner2, corner3) = EventText.PhoneStatus(race, me, _cars.Detector.LapsCompleted, -msToGo);
            Set(_corner1, corner1);
            Set(_corner2, corner2);
            Set(_corner3, corner3);

            // Tag has no items, so the slot says who is It instead.
            string role = EventText.TagRole(race, me, NetworkSession.NowMs);
            if (role != null)
            {
                Set(_itemSlot, role);
                _itemSlot.style.color = race.ItId == me ? ItColour : Color.white;
                return;
            }

            var held = _session.Items?.Held ?? ItemKind.None;
            Set(_itemSlot, held == ItemKind.None ? "—" : ItemNames.Label(held));
            _itemSlot.style.color = held == ItemKind.None ? UiKit.Muted : UiKit.Accent;
        }

        /// <summary>
        /// Pops up each change of It in Tag (design doc §7.0) where Monster Jam's scores pop up, and thumps the phone
        /// of the player tagged, or in Reverse Tag of the player It was taken from.
        /// </summary>
        private void PopUpTags(IRaceView race, byte me)
        {
            byte it = EventCars.MarkedIt(race);
            string tag = EventText.TagBanner(
                race.Mode,
                _shownIt,
                it,
                me,
                id => _session.TryFindPlayer(id, out var player) ? player.Name : "Someone");
            if (tag != null)
            {
                _stuntText = tag;
                _stuntUntil = Time.unscaledTime + TagPopupSeconds;
                bool thump = race.Mode == GameMode.ReverseTag
                    ? _shownIt == me
                    : it == me && _shownIt != HostSession.NoPlayer;
                if (thump)
                {
                    Vibration.Play(Core.Driving.HapticPatterns.Tagged);
                }
            }

            _shownIt = it;
        }

        /// <summary>Everything the results show, so they rebuild only when one of these changes.</summary>
        private string ResultsSignature(IRaceView race, CupStandingsMessage table)
        {
            _signature.Clear().Append("results/");
            foreach (var r in race.Results.Results)
            {
                _signature.Append(r.PlayerId).Append(r.Position).Append(r.RaceTimeMs).Append(r.DidNotFinish).Append(r.Points).Append('|');
            }

            _signature.Append(_session.Players.Count).Append(_session.LeadsRoom).Append(_session.LeaderId);
            if (table != null)
            {
                _signature.Append(_cup.StandingsSignature(table));
            }

            return _signature.ToString();
        }

        private void BuildResults(IRaceView race, byte me, CupStandingsMessage table)
        {
            // The results, with the cup table beside them in a cup; its buttons replace the lobby button.
            var row = UiKit.Row();
            row.style.position = Position.Absolute;
            row.style.top = 120f;
            row.style.left = row.style.right = 0f;
            row.style.justifyContent = Justify.Center;
            row.style.alignItems = Align.FlexStart;

            var panel = UiKit.Panel(560f);
            panel.Add(UiKit.Heading("Results"));
            foreach (var r in race.Results.Results)
            {
                bool stillHere = _session.TryFindPlayer(r.PlayerId, out var player);

                // In an arena the time is how long the player lasted; Monster Jam shows the points instead.
                string time = EventText.ResultDetail(race.Mode, r);
                string tag = r.PlayerId == me ? " (you)" : !stillHere ? " (left)" : player.IsBot ? " (bot)" : string.Empty;
                var colour = CarColours.ForIndex(stillHere ? player.ColourIndex : r.PlayerId);
                panel.Add(UiKit.ResultLine(colour, $"{RaceFormat.Ordinal(r.Position)}  {r.Name}{tag}", time));
            }

            panel.Add(UiKit.Space(16f));
            if (_session.LeadsRoom && table == null)
            {
                panel.Add(UiKit.Button("Back to lobby", () => _session.Command(LobbyCommand.BackToLobby), primary: true, sound: UiSound.Back));
            }
            else if (table == null)
            {
                // On a server the room leader moves things on; on a phone host, the host does.
                bool leaderIsGuest = _session.TryFindPlayer(_session.LeaderId, out var leader) && !leader.IsHost;
                panel.Add(UiKit.Text(leaderIsGuest ? "Waiting for the room leader..." : "Waiting for the host...", 20, UiKit.Muted));
            }

            row.Add(panel);
            if (table != null)
            {
                row.Add(UiKit.Space(40f));
                string self = _session.TryFindPlayer(me, out var mine) ? mine.Name : string.Empty;
                row.Add(_cup.BuildStandings(table, self, out _cupCountdown));
            }

            _view.Add(row);
        }
    }
}
