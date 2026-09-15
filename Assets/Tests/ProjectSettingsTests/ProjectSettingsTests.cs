using NSubstitute;
using NUnit.Framework;
using System.Collections;
using System.Linq;
using Unity.MLAgents;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public class ProjectSettingsTests
{
    private Scene _previousScene;
    private Scene _testScene;

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        _previousScene = SceneManager.GetActiveScene();

        var operation = EditorSceneManager.LoadSceneAsyncInPlayMode(
            "Assets/Tests/Scenes/DrivingTestScene.unity",
            new LoadSceneParameters(LoadSceneMode.Additive)
        );

        yield return operation;

        _testScene = SceneManager.GetSceneByName("DrivingTestScene");
        SceneManager.SetActiveScene(_testScene);
    }

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        if (_previousScene.IsValid() && _previousScene.isLoaded)
            SceneManager.SetActiveScene(_previousScene);

        if (_testScene.IsValid() && _testScene.isLoaded)
        {
            var operation = SceneManager.UnloadSceneAsync(_testScene);
            yield return operation;
        }
    }

    [UnityTest]
    public IEnumerator LoadEnvironmentVariablesTest()
    {
        var settings = ProjectSettings.GetProjectSettings();
        IEnvironmentParameters environmentParameters = Substitute.For<IEnvironmentParameters>();
        environmentParameters.GetWithDefault("pixel_observation_stacks", Arg.Any<float>()).Returns(9);
        environmentParameters.GetWithDefault("pixel_stacked_vectors", Arg.Any<float>()).Returns(10);
        environmentParameters.GetWithDefault("pixel_render_texture_size_x", Arg.Any<float>()).Returns(999);
        environmentParameters.GetWithDefault("pixel_render_texture_size_y", Arg.Any<float>()).Returns(1999);
        PixelVisionAgent pixelVisionAgent = (PixelVisionAgent)settings.VisionAgents.First();
        pixelVisionAgent.EnvironmentParameters = environmentParameters;

        settings.gameObject.SetActive(true);

        Assert.IsNotNull(settings);
        Assert.AreEqual(9, pixelVisionAgent.ObservationStacks);
        Assert.AreEqual(10, pixelVisionAgent.StackedVectors);
        Assert.AreEqual(999, pixelVisionAgent.RenderTextureSizeX);
        Assert.AreEqual(1999, pixelVisionAgent.RenderTextureSizeY);

        yield return null;
    }
}