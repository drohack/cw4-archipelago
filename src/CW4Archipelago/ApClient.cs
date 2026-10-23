using System;
using System.Collections.Generic;
using System.Threading;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Archipelago.MultiClient.Net;
using Archipelago.MultiClient.Net.Enums;
using Archipelago.MultiClient.Net.Helpers;
using Archipelago.MultiClient.Net.Models;
using Archipelago.MultiClient.Net.MessageLog.Messages;
using BepInEx.Logging;
using CW4Archipelago.Core;
using Newtonsoft.Json;

namespace CW4Archipelago;

public enum ConnectionStatus { Disconnected, Connecting, Connected, Failed }

/// <summary>
/// Owns the MultiClient.Net session and translates it into SlotState changes.
/// All socket-thread callbacks are marshalled to the game main thread through
/// the dispatch delegate, so anything this class reaches that touches Unity
/// (ModCore.EnqueueToast, the StateChanged and LineReceived handlers) runs on
/// the main thread; nothing here calls Unity directly.
/// </summary>
public sealed class ApClient
{
    public const string Game = "Creeper World 4";
    private static readonly Version ApVersion = new(0, 5, 0);

    private readonly ManualLogSource _log;
    private readonly Action<Action> _dispatch;
    private readonly SlotStore _store;

    private ArchipelagoSession? _session;

    private SlotState _state = new();

    /// <summary>The live slot state.
    ///
    /// Assigning it re-wires the change events, because connecting REPLACES the
    /// object rather than mutating it - so anything subscribed to the old
    /// instance would be left listening to a corpse. Forwarding the state's own
    /// events to StateChanged means one subscription serves every consumer and
    /// covers every received item and every checked location, including checks
    /// the server reports.</summary>
    public SlotState State
    {
        get => _state;
        private set
        {
            if (ReferenceEquals(_state, value))
                return;
            if (_state != null)
            {
                _state.ItemsChanged -= RaiseChanged;
                _state.LocationsChanged -= RaiseChanged;
            }
            _state = value;
            if (_state != null)
            {
                _state.ItemsChanged += RaiseChanged;
                _state.LocationsChanged += RaiseChanged;
            }
            RaiseChanged();
        }
    }
    public ConnectionStatus Status { get; private set; } = ConnectionStatus.Disconnected;
    public string StatusText { get; private set; } = "not connected";
    public bool Connected => Status == ConnectionStatus.Connected;

    public event Action? StateChanged;         // raised on the main thread after any change
    public event Action<System.Collections.Generic.List<Appliers.MsgSpan>, bool>? LineReceived;  // colored parts + relevance, main thread

    /// <summary>Wire the initial state's events; the property setter handles
    /// every later replacement.</summary>
    private void WireInitialState()
    {
        _state.ItemsChanged += RaiseChanged;
        _state.LocationsChanged += RaiseChanged;
    }

    public ApClient(ManualLogSource log, Action<Action> dispatch, string storeRoot)
    {
        _log = log;
        _dispatch = dispatch;
        _store = new SlotStore(storeRoot);
        WireInitialState();
        LoadCachedSlot();
    }

    /// <summary>Start on the last slot played, before any server is reached, so
    /// an unreachable host does not lock every mission. Checks made offline queue
    /// and are pushed on the next connect to the same (seed, slot); see
    /// SessionReconcile for what a connect keeps.</summary>
    private void LoadCachedSlot()
    {
        try
        {
            var cached = _store.LoadLast();
            if (cached == null)
                return;
            State = cached;
            var owed = cached.PendingChecks.Count;
            SetStatus(ConnectionStatus.Disconnected,
                $"offline - playing cached slot {cached.Slot}"
                + (owed > 0 ? $" ({owed} check(s) queued)" : ""));
            _log.LogInfo(
                $"AP OFFLINE: loaded cached slot='{cached.Slot}' seed='{cached.Seed}' " +
                $"items={cached.ReceivedItems.Count} checked={cached.CheckedLocations.Count} pending={owed}");
        }
        catch (Exception e)
        {
            // Never let a bad cache stop the game from starting.
            _log.LogWarning($"cached slot load failed, starting empty: {e.Message}");
        }
    }

    private void Persist()
    {
        try { if (!string.IsNullOrEmpty(State.Seed)) _store.Save(State); }
        catch (Exception e) { _log.LogWarning($"slot cache save failed: {e.Message}"); }
    }

    private string _lastHost = "";
    private int _lastPort;
    private string _lastSlot = "";
    private string _lastPass = "";

    /// <summary>Connect, superseding anything already in flight, so a CONNECT
    /// click is never ignored while a retry is running.
    ///
    /// Every attempt carries a generation. Bumping it makes the in-flight one
    /// stale, so when it finally returns it cannot set a status, schedule a
    /// retry, or install a session behind a newer request or a deliberate
    /// disconnect.</summary>
    public void Connect(string host, int port, string slot, string password)
    {
        _lastHost = host; _lastPort = port; _lastSlot = slot; _lastPass = password;
        _manualDisconnect = false;
        _retryCount = 0;   // a manual/menu connect restarts the backoff at 5s
        // Also re-arm the scheduler flag: the generation bump below makes any
        // pending retry a no-op, so a stale `true` here would block every later
        // retry. See docs/design/2026-09-04-offline-and-disconnects.md "The
        // reference client is the model"; tools/offline-test.sh asserts the
        // retry keeps going.
        _reconnecting = false;
        int gen = ++_connectGen;
        SetStatus(ConnectionStatus.Connecting, $"connecting to {host}:{port} as {slot}...");
        StartConnectWatched(0, gen, host, port, slot, password);
    }

    /// <summary>Bumped by every connect and every disconnect. An attempt whose
    /// generation is stale must have no effect.</summary>
    private int _connectGen;

    /// <summary>How long one connect attempt may take before it is abandoned.
    ///
    /// A failure against an unreachable host normally reports back within
    /// seconds (proven: unreachable-host-fails-in-seconds
    /// (docs/proven-requirements.json)). This is set far above that because the
    /// point is to catch a HANG, not to cut a slow-but-working attempt short -
    /// being wrong in that direction would turn a bad connection into no
    /// connection.</summary>
    private const int ConnectWatchdogSeconds = 45;

    /// <summary>Start a connect attempt that cannot hang the chain.
    ///
    /// Any TryConnectAndLogin can intermittently fail to return (proven:
    /// connect-attempt-can-hang (docs/proven-requirements.json)), so the backoff
    /// must not be staked on that call coming back. If it has not returned
    /// within ConnectWatchdogSeconds the attempt is ABANDONED: the generation is
    /// bumped so every IsStale guard in ConnectBlocking rejects it (a thread that
    /// finally wakes up cannot install a session nobody is waiting for), and the
    /// next attempt is scheduled as though this one had failed.</summary>
    private void StartConnectWatched(int attempt, int gen, string host, int port,
                                     string slot, string password)
    {
        var done = new ManualResetEventSlim(false);
        OffPool($"cw4ap-connect-{attempt}", () =>
        {
            try { ConnectBlocking(gen, host, port, slot, password); }
            finally { done.Set(); }
        });
        OffPool($"cw4ap-watchdog-{attempt}", () =>
        {
            if (done.Wait(TimeSpan.FromSeconds(ConnectWatchdogSeconds)))
                return;                      // returned in time, nothing to do
            _dispatch(() =>
            {
                if (IsStale(gen) || _manualDisconnect)
                    return;                  // already superseded or stood down
                _log.LogWarning(
                    $"AP RECONNECT: attempt {attempt} did not return within " +
                    $"{ConnectWatchdogSeconds}s - abandoning it and carrying on");
                _connectGen++;               // the hung attempt is now stale
                SetStatus(ConnectionStatus.Failed, "cannot reach server: attempt timed out");
                ScheduleReconnect();
            });
        });
    }

    /// <summary>Run long, BLOCKING work on its own background thread, never on
    /// the thread pool: a pooled connect that blocks for the whole connect
    /// timeout can starve the timer continuation that resumes the backoff. One
    /// thread per attempt costs nothing at this frequency and cannot be
    /// starved.</summary>
    private static void OffPool(string name, Action work)
    {
        var th = new Thread(() =>
        {
            try { work(); } catch { }
        });
        th.IsBackground = true;     // must never hold the game open
        th.Name = name;
        th.Start();
    }
    private bool IsStale(int gen) => gen != _connectGen;

    private void ConnectBlocking(int gen, string host, int port, string slot, string password)
    {
        // Ownership of `session` passes to OnLoginSuccess on the happy path only,
        // so the finally below closes it on every other outcome - otherwise each
        // failed retry would leak a live session.
        ArchipelagoSession? session = null;
        bool handedOn = false;
        try
        {
            session = ArchipelagoSessionFactory.CreateSession(host, port);
            var result = session.TryConnectAndLogin(
                Game, slot, ItemsHandlingFlags.AllItems, ApVersion,
                tags: null, uuid: null,
                password: string.IsNullOrEmpty(password) ? null : password,
                requestSlotData: true);

            if (result is LoginSuccessful success)
            {
                var opened = session;
                handedOn = true;        // the dispatch below owns it now
                _dispatch(() =>
                {
                    if (IsStale(gen))
                    {
                        // A newer request or a disconnect happened while this was
                        // negotiating. Close it rather than installing a session
                        // nobody asked for any more.
                        _log.LogInfo("AP: discarding a superseded connection");
                        try { opened.Socket.DisconnectAsync(); } catch { }
                        return;
                    }
                    OnLoginSuccess(opened, slot, success);
                });
            }
            else
            {
                // Two very different failures arrive down this one path.
                //
                // A REFUSAL is the server answering: wrong slot name, wrong
                // password, wrong game, incompatible version. Retrying cannot
                // help, and the reference client does not auto-retry one either.
                // Show it and stop, so a typo says so instead of spinning forever.
                //
                // Anything else is the transport: unreachable host, timeout, DNS.
                // Those are what the backoff is for. A server that is down comes
                // back as a LoginFailure, not an exception, which is why this is
                // not a catch (proven: server-down-is-loginfailure
                // (docs/proven-requirements.json)).
                var failure = result as LoginFailure;
                var errors = failure != null ? string.Join("; ", failure.Errors) : "unknown error";
                var refused = failure?.ErrorCodes is { Length: > 0 };
                _dispatch(() =>
                {
                    if (IsStale(gen)) return;
                    if (refused)
                    {
                        SetStatus(ConnectionStatus.Failed, $"login refused: {errors}");
                        _log.LogWarning($"AP LOGIN REFUSED (not retrying): {errors}");
                        return;
                    }
                    SetStatus(ConnectionStatus.Failed, $"cannot reach server: {errors}");
                    ScheduleReconnect();
                });
            }
        }
        catch (Exception e)
        {
            _dispatch(() =>
            {
                if (IsStale(gen)) return;
                SetStatus(ConnectionStatus.Failed, $"connect error: {e.Message}");
                ScheduleReconnect();
            });
        }
        finally
        {
            if (!handedOn && session != null)
            {
                // A failed or superseded attempt must not leave its socket
                // alive. Best-effort by design: the session may never have
                // opened at all.
                try { session.Socket.DisconnectAsync(); } catch { }
            }
        }
    }

    private void OnLoginSuccess(ArchipelagoSession session, string slot, LoginSuccessful success)
    {
        _session = session;

        var seed = session.RoomState.Seed ?? "";

        // Isolate the game's Farsite saves for this slot before anything reads
        // them, so a save from another seed can't appear in this one's load list.
        Appliers.SaveArchiver.SwitchTo(seed, slot, m => _log.LogInfo(m));
        var hintsJson = JsonConvert.SerializeObject(success.SlotData ?? new Dictionary<string, object>());
        var hints = SlotData.FromJson(hintsJson);

        var allLocations = session.Locations.AllLocations
            .Select(id => session.Locations.GetLocationNameFromId(id, Game))
            .Where(n => !string.IsNullOrEmpty(n))
            .ToList();
        var checkedNames = session.Locations.AllLocationsChecked
            .Select(id => session.Locations.GetLocationNameFromId(id, Game))
            .Where(n => !string.IsNullOrEmpty(n))
            .ToList();
        var received = session.Items.AllItemsReceived.Select(i => i.ItemName).ToList();

        // What survives a connect is decided in Core (SessionReconcile.OnConnected),
        // where it is tested: the server's AllLocationsChecked is authoritative;
        // queued checks, a queued goal and the trap mark are ours to carry.
        var state = SessionReconcile.OnConnected(
            State, _store.Load(seed, slot),
            seed, slot, hints, allLocations, received, checkedNames);
        State = state;

        session.Items.ItemReceived += OnItemReceived;
        session.MessageLog.OnMessageReceived += OnServerMessage;
        session.Socket.SocketClosed += _ => _dispatch(() => OnSocketClosed());

        // Checks this client did not make (an admin `/send_location`, a
        // `!collect`, another client on the same slot) arrive here, so the map
        // updates without waiting for a reconnect.
        session.Locations.CheckedLocationsUpdated += OnServerChecked;

        _retryCount = 0;   // healthy connection restarts the backoff at 5s
        SetStatus(ConnectionStatus.Connected, $"connected as {slot} (seed {seed})");
        _log.LogInfo($"AP CONNECTED slot='{slot}' seed='{seed}' locations={allLocations.Count} received={received.Count}");

        // Does this mod match the apworld that built the seed? Warn, never
        // refuse - see VersionRules.
        var versionNote = VersionRules.Describe(Plugin.Version, State.Hints.WorldVersion);
        if (versionNote != null)
        {
            _log.LogWarning($"AP VERSION MISMATCH: {versionNote}");
            ModCore.EnqueueToast(versionNote);
        }
        // The seed's shape, in one greppable line: which missions start unlocked
        // is decided per seed, so players and harnesses read it here rather than
        // guess.
        _log.LogInfo(
            $"AP SEED SHAPE: starters=[{string.Join(",", hints.StarterMissions)}] " +
            $"missionsForFinale={hints.MissionsForFinale}");

        FlushPending();
        Persist();
    }

    /// <summary>Locations the SERVER says are checked, which this client may
    /// never have touched.
    ///
    /// Fires on the socket thread, so the work is marshalled like every other
    /// callback here. ReconcileChecked does the rest: it folds them into the
    /// checked set, drops any that were queued for sending, and raises
    /// LocationsChanged, which becomes StateChanged and then a tracker
    /// invalidate - so nothing else has to know about this path.</summary>
    private void OnServerChecked(ReadOnlyCollection<long> newCheckedLocations)
    {
        if (newCheckedLocations == null || newCheckedLocations.Count == 0)
            return;
        var names = new List<string>();
        foreach (var id in newCheckedLocations)
        {
            string? name = null;
            try { name = _session?.Locations.GetLocationNameFromId(id, Game); } catch { }
            if (!string.IsNullOrEmpty(name))
                names.Add(name!);
        }
        if (names.Count == 0)
            return;
        _dispatch(() =>
        {
            if (!State.ReconcileChecked(names))
                return;                 // already knew about all of them
            _log.LogInfo($"AP SERVER CHECKED: {string.Join(", ", names)}");
            Persist();
        });
    }

    private void OnItemReceived(ReceivedItemsHelper helper)
    {
        // Drain on the socket thread into a local list, apply on the main thread.
        var names = new List<string>();
        while (helper.Any())
            names.Add(helper.DequeueItem().ItemName);
        if (names.Count == 0)
            return;
        _dispatch(() =>
        {
            foreach (var n in names)
            {
                State.ReceiveItem(n);
                _log.LogInfo($"AP ITEM RECEIVED: {n}");
            }
            Persist();
            RaiseChanged();
        });
    }

    private void OnServerMessage(Archipelago.MultiClient.Net.MessageLog.Messages.LogMessage message)
    {
        string text;
        var spans = new System.Collections.Generic.List<Appliers.MsgSpan>();
        try
        {
            text = message.ToString();
            foreach (var part in message.Parts)
            {
                string hex;
                try { var c = part.Color; hex = $"{c.R:X2}{c.G:X2}{c.B:X2}"; }
                catch { hex = "FFFFFF"; }
                spans.Add(new Appliers.MsgSpan(part.Text ?? "", hex));
            }
        }
        catch { return; }
        if (spans.Count == 0)
            return;
        bool relevant;
        try { var (k, r) = Classify(message); relevant = Core.MessageRelevance.IsRelevant(k, r); }
        catch { relevant = true; }
        _dispatch(() =>
        {
            _log.LogInfo($"AP MESSAGE: relevant={(relevant ? 1 : 0)} {text}");
            LineReceived?.Invoke(spans, relevant);
        });
    }

    /// <summary>Map a server LogMessage to (kind, related-to-active-player) so the
    /// pure Core.MessageRelevance predicate can decide default visibility. Derived
    /// item types are matched before their ItemSendLogMessage base.</summary>
    private static (Core.ApMessageKind kind, bool related) Classify(LogMessage m)
    {
        bool related =
            m is ItemSendLogMessage ism ? ism.IsRelatedToActivePlayer :
            m is PlayerSpecificLogMessage psm ? psm.IsRelatedToActivePlayer : false;
        Core.ApMessageKind kind = m switch
        {
            HintItemSendLogMessage => Core.ApMessageKind.Hint,
            ItemCheatLogMessage => Core.ApMessageKind.ItemCheat,
            ItemSendLogMessage => Core.ApMessageKind.ItemSend,
            ChatLogMessage => Core.ApMessageKind.Chat,
            ServerChatLogMessage => Core.ApMessageKind.ServerChat,
            AdminCommandResultLogMessage => Core.ApMessageKind.AdminCommandResult,
            CommandResultLogMessage => Core.ApMessageKind.CommandResult,
            CollectLogMessage => Core.ApMessageKind.Collect,
            ReleaseLogMessage => Core.ApMessageKind.Release,
            GoalLogMessage => Core.ApMessageKind.Goal,
            JoinLogMessage => Core.ApMessageKind.Join,
            LeaveLogMessage => Core.ApMessageKind.Leave,
            TagsChangedLogMessage => Core.ApMessageKind.TagsChanged,
            CountdownLogMessage => Core.ApMessageKind.Countdown,
            TutorialLogMessage => Core.ApMessageKind.Tutorial,
            _ => Core.ApMessageKind.Other,
        };
        return (kind, related);
    }

    /// <summary>Send a chat line (or a leading-! server command) to the server.
    /// No-op when not connected. The server echoes it back via OnServerMessage.</summary>
    public void Say(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        var s = _session;
        if (s == null || !Connected) { _log.LogInfo("SAY ignored (not connected)"); return; }
        try { s.Say(text); _log.LogInfo($"SAY: {text}"); }
        catch (Exception e) { _log.LogWarning($"Say failed: {e.Message}"); }
    }

    private void OnSocketClosed()
    {
        session_ItemsUnsubscribe();
        if (_manualDisconnect)
            // Intentional disconnect; status was already reported. Do NOT clear
            // the flag: the close event can arrive more than once per
            // disconnect (proven: socket-closed-fires-more-than-once
            // (docs/proven-requirements.json)), and a second arrival must not
            // reconnect. Only Connect() clears it, as CommonClient does with
            // disconnected_intentionally.
            return;
        SetStatus(ConnectionStatus.Disconnected, "disconnected - will retry");
        ScheduleReconnect();
    }

    private const int MaxRetryDelaySeconds = 60;
    private int _retryCount;
    private bool _reconnecting;

    /// <summary>Retry until a deliberate disconnect, backing off 5, 10, 20, 40,
    /// then every 60 seconds, in-game and at the menu. Matches CommonClient's
    /// unbounded retry except for the 60s cap (pure doubling reaches an hour by
    /// attempt twelve). A manual disconnect stops it (_manualDisconnect); a
    /// manual or menu connect and a successful login reset the backoff.</summary>
    private void ScheduleReconnect()
    {
        if (_reconnecting) return;
        if (_manualDisconnect) return;
        _reconnecting = true;
        _retryCount++;
        int attempt = _retryCount;
        int delay = attempt >= 5 ? MaxRetryDelaySeconds
            : Math.Min(MaxRetryDelaySeconds, 5 * (1 << (attempt - 1)));
        var host = _lastHost; var port = _lastPort; var slot = _lastSlot; var pass = _lastPass;
        int gen = _connectGen;
        _log.LogInfo($"AP RECONNECT: attempt {attempt} scheduled in {delay}s");
        // Every exit from the thread below is logged, so a retry that never
        // fired is distinguishable from one still waiting.
        OffPool($"cw4ap-retry-{attempt}", () =>
        {
            try
            {
                Thread.Sleep(delay * 1000);
                _reconnecting = false;
                // A manual connect or a disconnect during the wait wins.
                if (IsStale(gen))
                {
                    _log.LogInfo($"AP RECONNECT: attempt {attempt} superseded (newer request)");
                    return;
                }
                if (_manualDisconnect)
                {
                    _log.LogInfo($"AP RECONNECT: attempt {attempt} dropped (disconnected on purpose)");
                    return;
                }
                if (Status == ConnectionStatus.Connected)
                {
                    _log.LogInfo($"AP RECONNECT: attempt {attempt} not needed (already connected)");
                    return;
                }
                _log.LogInfo($"AP RECONNECT: attempt {attempt} firing");
                StartConnectWatched(attempt, gen, host, port, slot, pass);
            }
            catch (Exception e)
            {
                // Nothing awaits this thread, so without this log an exception
                // would stop the chain silently.
                _reconnecting = false;
                _log.LogWarning($"AP RECONNECT: attempt {attempt} threw: {e}");
            }
        });
    }

    private void session_ItemsUnsubscribe()
    {
        try { if (_session != null) _session.Items.ItemReceived -= OnItemReceived; } catch { }
        try { if (_session != null) _session.Locations.CheckedLocationsUpdated -= OnServerChecked; } catch { }
    }

    /// <summary>Send checks for the named locations (and queue any that fail).</summary>
    public void SendChecks(IEnumerable<string> locationNames)
    {
        var names = locationNames.Distinct().ToList();
        if (names.Count == 0)
            return;
        if (!Connected || _session == null)
        {
            foreach (var n in names)
                if (!State.PendingChecks.Contains(n))
                    State.PendingChecks.Add(n);
            _log.LogInfo($"AP CHECKS QUEUED (offline): {string.Join(", ", names)}");
            Persist();
            return;
        }
        var ids = new List<long>();
        foreach (var n in names)
        {
            long id = 0;
            try { id = _session.Locations.GetLocationIdFromName(Game, n); } catch { }
            if (id > 0)
            {
                ids.Add(id);
            }
            else
            {
                // Could not resolve (name mismatch, datapackage not ready) -
                // keep it queued rather than dropping it.
                if (!State.PendingChecks.Contains(n))
                    State.PendingChecks.Add(n);
                _log.LogWarning($"AP CHECK UNRESOLVED (re-queued): '{n}'");
            }
        }
        if (ids.Count > 0)
        {
            try
            {
                _session.Locations.CompleteLocationChecks(ids.ToArray());
                _log.LogInfo($"AP CHECKS SENT: {string.Join(", ", names)}");
            }
            catch (Exception e)
            {
                // Send failed on a dead socket - re-queue everything and treat
                // as a drop so the auto-reconnect kicks in.
                foreach (var n in names)
                    if (!State.PendingChecks.Contains(n))
                        State.PendingChecks.Add(n);
                _log.LogWarning($"AP CHECKS SEND FAILED (re-queued, handling as drop): {e.Message}");
                Persist();
                OnSocketClosed();
                return;
            }
        }
        Persist();
    }

    public void SendGoal()
    {
        if (Connected && _session != null)
        {
            _session.SetGoalAchieved();
            State.GoalPending = false;
            _log.LogInfo("AP GOAL ACHIEVED sent");
        }
        else
        {
            // Queued like an offline check: SessionReconcile carries it across
            // the next connect and FlushPending sends it. Logged so an offline
            // goal is visible.
            State.GoalPending = true;
            _log.LogInfo("AP GOAL QUEUED (offline) - will be sent on reconnect");
            Persist();
        }
    }

    private void FlushPending()
    {
        var pending = State.TakePendingChecks();
        if (pending.Count > 0)
        {
            SendChecks(pending);
            _log.LogInfo($"AP FLUSHED {pending.Count} queued check(s)");
        }
        if (State.GoalPending)
            SendGoal();
    }

    /// <summary>Periodic safety (called on a timer): retry any queued checks
    /// while connected, and detect a dropped socket the close event missed.</summary>
    public void RetryPendingIfConnected()
    {
        if (!Connected || _session == null)
            return;

        // Detect a drop the SocketClosed event did not surface (an ungraceful
        // server death can leave the websocket without firing a close). If the
        // socket reports not-connected while we still think we are, handle it
        // as a drop (which schedules the auto-reconnect).
        bool socketUp = true;
        try { socketUp = _session.Socket.Connected; } catch { socketUp = false; }
        if (!socketUp)
        {
            _log.LogInfo("AP: socket reports disconnected (missed close) - handling as drop");
            OnSocketClosed();
            return;
        }

        if (State.PendingChecks.Count > 0)
            FlushPending();
    }

    private bool _manualDisconnect;

    public void Disconnect()
    {
        _manualDisconnect = true;   // suppress auto-reconnect for an intentional disconnect
        _connectGen++;              // and cancel any attempt still negotiating
        // The pending retry the bump just invalidated clears this only when its
        // sleep ends (up to 60 s), so clear it here as well. Connect() also
        // clears it, which is what actually unblocks a later reconnect -
        // this keeps the flag honest in between rather than leaving it claiming
        // a retry is scheduled when none is.
        _reconnecting = false;
        session_ItemsUnsubscribe();
        try { _session?.Socket.DisconnectAsync(); } catch { }
        _session = null;
        SetStatus(ConnectionStatus.Disconnected, "disconnected");
    }

    private void SetStatus(ConnectionStatus status, string text)
    {
        Status = status;
        StatusText = text;
        _log.LogInfo($"AP STATUS: {text}");
        RaiseChanged();
    }

    private void RaiseChanged() => StateChanged?.Invoke();
}
