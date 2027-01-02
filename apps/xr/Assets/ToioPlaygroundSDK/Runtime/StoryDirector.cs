using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;

namespace toio.Playground
{
    // Only Next starts a story turn. Local previews use the same motion checks
    // and never commit a cue or prepare a new one.
    internal sealed class StoryDirector
    {
        internal const string EmptySession = "{\"history\":[],\"characters\":[]}";
        internal const int Turns = 12;
        readonly ToioManager manager;
        readonly StoryPlayback playback;
        readonly string service;
        UnityWebRequest request;
        // Keep the slot numbers here even when only a subset goes to the server.
        StoryRover[] starts;

        public StorySetup Setup { get; private set; } = StorySetup.Farm();
        public StoryCue Last { get; private set; }
        public StoryCue Ready { get; private set; }
        public StoryCue Playing { get; private set; }
        public StoryMovement Previewing { get; private set; }
        public readonly List<string> Passages = new();
        public readonly List<int> Performers = new();
        public int Goal = -1;
        public string Message { get; private set; }
        public bool Loading => request != null;
        public bool Finished => Last?.number == Turns;
        public int Number => (Last?.number ?? 0) + 1;

        public StoryDirector(ToioManager manager, string server)
        {
            this.manager = manager;
            playback = new StoryPlayback(manager);
            service = server.TrimEnd('/') + "/story/xr/";
        }

        public void Stop(string reason = null)
        {
            request?.Abort();
            request?.Dispose();
            request = null;
            playback.Stop();
            Playing = Ready = null;
            Previewing = null;
            starts = null;
            Message = reason;
        }

        public void Reset(StorySetup setup = null)
        {
            Stop();
            if (setup != null)
            {
                // Changing the story must not erase movements taught on this mat.
                foreach (var movement in setup.library)
                {
                    if (Setup.library.Count == StorySetup.MaxMovements) break;
                    if (!Setup.HasMovement(movement.name)) Setup.library.Add(movement);
                }
                setup.library = Setup.library;
                Setup = setup;
            }
            Last = null;
            Passages.Clear();
            Performers.Clear();
            Goal = -1;
        }

        public void LoadSetup()
        {
            if (Loading || playback.Active) return;
            Stop();
            Send(null);
        }

        public bool Present(int index)
        {
            var actor = manager.actors[index];
            return actor && actor.CanMove && manager.board.TryGetMatTarget(actor.MatPosition, out _);
        }

        public void Prepare()
        {
            if (Loading || playback.Active || Ready != null || Finished) return;
            if (Setup.library.Count == 0) { Stop("Teach and save a movement first."); return; }
            if (manager.board.PlayableRect != new RectInt(120, 164, 260, 172))
            {
                Stop("Stories use the simple mat with a 22-dot margin.");
                return;
            }
            if (manager.IsConnecting || Array.Exists(manager.actors, a => a && a.Movement.IsMoving))
            {
                Stop("Wait for the cubes to finish connecting or moving.");
                return;
            }
            starts = new StoryRover[manager.actors.Length];
            for (int i = 0; i < starts.Length; i++)
            {
                if (!Present(i)) continue;
                starts[i] = StoryRover.From(manager.actors[i], i + 1);
            }
            var present = Array.FindAll(starts, pose => pose != null);
            if (present.Length == 0)
            {
                Stop("Place at least one connected cube inside the playable area.");
                return;
            }
            Performers.RemoveAll(id => starts[id - 1] == null);
            Message = null;
            Send(new StoryRequest
            {
                setup = Setup, session = Last?.session ?? EmptySession,
                rovers = present, performers = Performers, goal = Goal,
            });
        }

        void Send(StoryRequest body)
        {
            try
            {
                request = body == null ? UnityWebRequest.Get(service + "setup")
                    : UnityWebRequest.Post(service + "prepare", JsonUtility.ToJson(body), "application/json");
                request.timeout = body == null ? 10 : 120;
                request.SendWebRequest();
            }
            catch (Exception e) when (e is InvalidOperationException or ArgumentException or UriFormatException)
            {
                Stop("Check the Story Server address and connection.");
            }
        }

        // Recheck the whole cast, including stationary characters that could now
        // occupy a route. Ignore a few dots of stationary tracking noise.
        bool Unchanged(bool playing = false)
        {
            if (starts == null || manager.actors.Length != starts.Length || manager.IsConnecting) return false;
            for (int i = 0; i < starts.Length; i++)
            {
                var actor = manager.actors[i];
                var pose = starts[i];
                if (Present(i) != (pose != null)) return false;
                if (playing || pose == null) continue;
                if (actor.Movement.IsMoving || Vector2.Distance(actor.MatPosition, new Vector2(pose.x, pose.y)) > 4 ||
                    Mathf.Abs(Mathf.DeltaAngle(actor.Heading, pose.heading)) > 8) return false;
            }
            return true;
        }

        public void Next()
        {
            if (Ready == null || playback.Active || Loading) return;
            if (!Unchanged()) { Stop("A cube moved. Prepare this turn again."); return; }
            if (!playback.Begin(Ready.tracks, out string error)) { Stop(error); return; }
            Playing = Ready;
            Ready = null;
            Message = null;
        }

        public bool WaypointClear(ToioActor actor, Vector2 from, Vector2 to) =>
            playback.WaypointClear(actor, from, to);

        public void Preview(int actorIndex, StoryMovement movement)
        {
            if (Loading || playback.Active || Ready != null) return;
            if (playback.BeginPreview(actorIndex, movement, out string error)) Previewing = movement;
            Message = error;
        }

        // Refresh the panel when a cue, request or movement changes state.
        public bool Tick()
        {
            if (Previewing != null)
            {
                if (!playback.Tick(out string error) && error == null) return false;
                Stop(error);
                return true;
            }
            if (Playing != null)
            {
                if (!Unchanged(playing: true))
                    Stop("The cast changed. Prepare this turn again.");
                else if (playback.Tick(out string error))
                {
                    Last = Playing;
                    Passages.Add(Last.narration);
                    Playing = null;
                    starts = null;
                    Performers.Clear();
                    Goal = -1;
                    if (Finished) playback.Stop();
                    else Prepare();
                }
                else if (!string.IsNullOrEmpty(error)) Stop(error);
                else return false;
                return true;
            }
            if (starts != null && !Unchanged())
            {
                Stop("A cube moved. Prepare this turn again.");
                return true;
            }
            if (request == null || !request.isDone) return false;
            using var reply = request;
            request = null;
            try
            {
                var json = reply.downloadHandler.text;
                if (reply.result != UnityWebRequest.Result.Success)
                {
                    string reason = reply.responseCode == 503 ? JsonUtility.FromJson<StoryError>(json)?.message : null;
                    Stop(reason ?? $"Check the story server at {reply.uri.Authority}.");
                }
                else if (reply.method == UnityWebRequest.kHttpVerbGET)
                {
                    if (json.Trim() == "null") Stop("Use Share with XR in the browser first.");
                    else
                    {
                        var setup = JsonUtility.FromJson<StorySetup>(json);
                        if (setup?.library == null || setup.zones == null || string.IsNullOrWhiteSpace(setup.story))
                            Stop("Could not read the browser setup.");
                        else
                        {
                            int before = Setup.library.Count;
                            int shared = setup.library.Count;
                            Reset(setup);
                            Message = shared == 0 ? "Loaded the opening and map. Kept your movements."
                                : $"Loaded the opening and map. Added {Setup.library.Count - before} of {shared} shared movements.";
                        }
                    }
                }
                else
                {
                    Ready = JsonUtility.FromJson<StoryCue>(json);
                    if (Ready?.number != Number || string.IsNullOrWhiteSpace(Ready.narration) ||
                        string.IsNullOrEmpty(Ready.session) || Ready.cast == null ||
                        Array.Exists(starts, s => s != null && (s.id > Ready.cast.Length || string.IsNullOrWhiteSpace(Ready.cast[s.id - 1]))) ||
                        Ready.landmarks?.Length != 4 || Ready.tracks == null || Ready.tracks.Length == 0 ||
                        Array.Exists(Ready.tracks, t => t == null || t.rover < 1 || t.rover > starts.Length ||
                            starts[t.rover - 1] == null || t.path is not { Length: > 0 } || Array.Exists(t.path, p => p == null)))
                        Stop("Invalid cue. Prepare this turn again.");
                }
            }
            catch (ArgumentException) { Stop("Could not read the story reply. Try again."); }
            return true;
        }
    }
}
