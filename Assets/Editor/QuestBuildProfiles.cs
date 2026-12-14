#if UNITY_ANDROID
using UnityEditor;

namespace toio.Playground.Editor
{
    // Opt this project into fast development builds without changing other SDK hosts.
    internal static class QuestBuildProfiles
    {
        [InitializeOnLoadMethod]
        static void Register() => BuildPlayerWindow.RegisterBuildPlayerHandler(options =>
            QuestBuild.RunBuild(options, BuildPlayerWindow.DefaultBuildMethods.BuildPlayer));
    }
}
#endif
