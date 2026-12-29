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

        public string Description => kind switch
        {
            "turn" => $"Turn {(degrees < 0 ? "left" : "right")} {Math.Abs(degrees)}°",
            "move" => $"{(dots < 0 ? "Backward" : "Forward")} {Math.Abs(dots)} dots",
            _ => $"Path   /   {samples[^1].ms / 1000f:0.0} s"
        };
    }

    [Serializable]
    internal sealed class StoryZone
    {
        public int id, x, y;
        public UnityEngine.Rect Bounds => new(x - 35, y - 27, 70, 54);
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
