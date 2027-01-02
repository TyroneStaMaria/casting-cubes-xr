using System;
using System.Collections.Generic;

namespace toio.Playground
{
    // JSON exchanged with the story service. Cube IDs are one-based in manager order.
    [Serializable]
    internal sealed class StorySample
    {
        public int x, y, ms;
    }

    [Serializable]
    internal sealed class StoryMovement
    {
        public string name, kind;
        public int dots, degrees;
        public StorySample[] samples;
        public int[] members;

        public bool Group => members is { Length: > 1 };
        public bool Straight => kind == "path" && samples is { Length: 2 } && samples[1] is { ms: 0 };

        public string Description => kind switch
        {
            "turn" => $"Turn {(degrees < 0 ? "left" : "right")} {Math.Abs(degrees)}°",
            "move" => $"{(dots < 0 ? "Backward" : "Forward")} {Math.Abs(dots)} dots",
            "path" when Straight => $"Straight   /   {Math.Sqrt(samples[1].x * samples[1].x + samples[1].y * samples[1].y):0} dots",
            _ => $"Path   /   {samples[^1].ms / 1000f:0.0} s"
        };
    }

    [Serializable]
    internal sealed class StoryZone
    {
        public const int Radius = 5;
        public int id, x, y;
        public UnityEngine.Rect Bounds => new(x - 35, y - 27, 70, 54);

        // Match pigPlaceAt in the story service. Only LLM-led uses this margin.
        public const int GuideMargin = 10;
        public bool Near(UnityEngine.Vector2 center) => Contains(center, GuideMargin);

        public bool Contains(UnityEngine.Vector2 center, int margin = 0)
        {
            float dx = Math.Max(0, Math.Abs(center.x - x) - Bounds.width / 2 + Radius);
            float dy = Math.Max(0, Math.Abs(center.y - y) - Bounds.height / 2 + Radius);
            return dx * dx + dy * dy <= (Radius + margin) * (Radius + margin);
        }
    }

    [Serializable]
    internal sealed class StorySetup
    {
        public const int MaxMovements = 12;
        public string story;
        public bool farm;
        public List<StoryMovement> library;
        public List<StoryZone> zones;

        public bool HasMovement(string name) =>
            library.Exists(m => string.Equals(m.name.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase));

        public static StorySetup Farm() => new()
        {
            story = "Old MacDonald read the roll. “Reach the far Gate in that order, one at a time, before dark!” A voice in the fog called the last name first.",
            farm = true,
            zones = new() { new StoryZone { id = 1, x = 250, y = 191 } },
            library = new(),
        };
    }

    [Serializable]
    internal class StoryPose
    {
        public float x, y, heading;
    }

    [Serializable]
    internal sealed class StoryRover : StoryPose
    {
        public int id;

        public static StoryRover From(ToioActor actor, int id) => new()
        {
            id = id, x = actor.MatPosition.x, y = actor.MatPosition.y, heading = actor.Heading,
        };
    }

    [Serializable]
    internal sealed class StoryTrack
    {
        public int rover;
        public string[] primitives;
        public StoryPose[] path;
    }

    [Serializable]
    internal sealed class StoryRequest
    {
        public StorySetup setup;
        public string session;
        public StoryRover[] rovers;
        public List<int> performers;
        public int goal;
    }

    [Serializable]
    internal sealed class DirectionRequest
    {
        public StoryRover[] rovers, arrival;
        public string session;
        public bool ensemble;
    }

    [Serializable]
    internal sealed class StoryDirection
    {
        [Serializable]
        public sealed class Performer
        {
            public int rover, goal;
            public UnityEngine.Vector2 spot;
        }

        public int number, total;
        public Performer[] performers;
        public string narration, session;
        public string[] cast, landmarks;
        public StoryZone[] zones;
    }

    [Serializable]
    internal sealed class StoryCue
    {
        public int number;
        public string narration, session;
        public string[] cast, landmarks;
        public StoryTrack[] tracks;
    }

    [Serializable]
    internal sealed class StoryError
    {
        public string message;
    }
}
