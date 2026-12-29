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
            _ => $"Drawn path   /   {samples[^1].ms / 1000f:0.0} s"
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
        public string story;
        public bool farm;
        public List<StoryMovement> library;
        public List<StoryZone> zones;

        public static StorySetup Farm() => new()
        {
            story = "Old MacDonald read the roll. “Reach the far Gate in that order, one at a time, before dark!” A voice in the fog called the last name first.",
            farm = true,
            zones = new() { new StoryZone { id = 1, x = 250, y = 191 } },
            library = new()
            {
                new StoryMovement { kind = "move", name = "Step forward", dots = 35 },
                new StoryMovement { kind = "move", name = "Make room", dots = -25 },
                new StoryMovement { kind = "turn", name = "Look left", degrees = -90 },
                new StoryMovement { kind = "turn", name = "Look right", degrees = 90 },
                new StoryMovement { kind = "turn", name = "Turn away", degrees = 180 },
                new StoryMovement { kind = "path", name = "Hesitate", samples = new[]
                {
                    new StorySample(), new StorySample { x = 10, ms = 200 },
                    new StorySample { x = 10, ms = 650 }, new StorySample { x = 22, ms = 900 },
                } },
            },
        };
    }

    [Serializable]
    internal sealed class StoryPose
    {
        public float x, y, heading;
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
        public StoryPose[] rovers;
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
