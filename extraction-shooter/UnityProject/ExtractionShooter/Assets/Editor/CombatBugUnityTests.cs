using System.IO;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

// Native Unity Test Runner; callbacks survive the PlayMode assembly reload.
[InitializeOnLoad]
public static class CombatBugUnityTests
{
    const string Key = "CombatBugRegression.TestSuite";
    static readonly TestRunnerApi api;
    static CombatBugUnityTests()
    {
        api = ScriptableObject.CreateInstance<TestRunnerApi>();
        api.RegisterCallbacks(new Callbacks());
    }
    public static void Begin(string mode)
    {
        if (EditorApplication.isPlaying) throw new System.InvalidOperationException("Stop Play first.");
        SessionState.SetString(Key, mode);
        string group = mode == "EditMode"
            ? "GourmetAbyss.CameraSystem.Tests.(CameraMathTests|CombatPerspectiveTests|PlanarSpriteSortingTests|WindSwayShaderTests)"
            : "GourmetAbyss.CameraSystem.Tests.CameraDirectorPlayModeTests";
        api.Execute(new ExecutionSettings(new Filter
        { testMode = mode == "EditMode" ? TestMode.EditMode : TestMode.PlayMode, groupNames = new[] { group } }));
    }
    sealed class Callbacks : ICallbacks
    {
        public void RunStarted(ITestAdaptor test) { }
        public void TestStarted(ITestAdaptor test) { }
        public void TestFinished(ITestResultAdaptor result) { }
        public void RunFinished(ITestResultAdaptor result)
        {
            string mode = SessionState.GetString(Key, "");
            if (string.IsNullOrEmpty(mode)) return;
            SessionState.EraseString(Key);
            Directory.CreateDirectory(CombatBugRegression.Output);
            File.WriteAllText(CombatBugRegression.Output + "/unity-" + mode + ".json", JsonConvert.SerializeObject(new
            { passed = result.PassCount, failed = result.FailCount, skipped = result.SkipCount, duration = result.Duration, status = result.ResultState }, Formatting.Indented));
            File.WriteAllText(CombatBugRegression.Output + "/unity-" + mode + ".xml", result.ToXml().OuterXml);
        }
    }
}
