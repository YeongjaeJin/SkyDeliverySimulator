using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace OurCity.Maps
{
    internal sealed class MapAttempt
    {
        public const string Build = "MapProgress-20261223.1";
        readonly object gate = new object();
        readonly Stopwatch watch = Stopwatch.StartNew();
        readonly Dictionary<string, long> times = new Dictionary<string, long>();
        readonly string operation, id = Guid.NewGuid().ToString("N").Substring(0, 12);
        string stage = "start", message, failedStage, failedLabel;
        long entered, confirmation;
        int completed, total, requests, retries, terrainRequests, wfsRequests, http;
        int unresolved, skipped, buildings, exclusions;
        bool finished;

        public MapAttempt(string operation, string message)
        {
            this.operation = operation;
            this.message = message;
        }

        void Accumulate(long now)
        {
            times.TryGetValue(stage, out long prior);
            times[stage] = prior + now - entered;
            entered = now;
        }

        public void Stage(string name, string label, int count = 0, int capacity = 0)
        {
            lock (gate)
            {
                if (finished) return;
                if (stage != name) Accumulate(watch.ElapsedMilliseconds);
                stage = name;
                message = label;
                completed = count;
                total = capacity;
            }
        }

        public void Count(int count) { lock (gate) completed = count; }
        public void Confirmed() { lock (gate) confirmation = watch.ElapsedMilliseconds; }
        public void NoteFailure()
        {
            lock (gate)
            {
                failedStage ??= stage;
                failedLabel ??= message;
            }
        }
        public string FailureLabel { get { lock (gate) return failedLabel ?? message; } }

        public (string message, long ms, int done, int total) Progress()
        {
            lock (gate) return (message, watch.ElapsedMilliseconds - confirmation, completed, total);
        }

        public void Request(bool terrain, bool retry)
        {
            lock (gate)
            {
                if (retry) { retries++; return; }
                requests++;
                if (terrain) terrainRequests++; else wfsRequests++;
            }
        }

        public void Http(int status) { lock (gate) http = status; }
        public void WfsResult(int boxes, int rejected)
        {
            lock (gate) { unresolved = boxes; skipped = rejected; }
        }

        public void MapResult(MapRecord map)
        {
            lock (gate)
            {
                unresolved = map.unresolvedBuildingBoxes;
                skipped = map.skippedBuildings;
                buildings = map.buildings;
                exclusions = map.outsideBuildings;
            }
        }

        public void Finish(string status, Exception failure = null)
        {
            string summary;
            lock (gate)
            {
                if (finished) return;
                finished = true;
                long end = watch.ElapsedMilliseconds;
                Accumulate(end);
                string stages = string.Join(",", times.Select(pair => $"{pair.Key}:{pair.Value}"));
                summary = $"[CityMapAttempt] build={Build} id={id} operation={operation} status={status} " +
                    $"stage={failedStage ?? stage} error={failure?.GetType().Name ?? "none"} total_ms={end} " +
                    $"confirmation_ms={confirmation} processing_ms={end - confirmation} stages_ms={stages} " +
                    $"requests={requests} terrain_requests={terrainRequests} wfs_requests={wfsRequests} retries={retries} last_http={http} " +
                    $"unresolved={unresolved} skipped={skipped} buildings={buildings} excluded={exclusions}";
            }
            UnityEngine.Debug.Log(summary);
        }
    }
}
