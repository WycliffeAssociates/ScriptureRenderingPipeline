using System.Text.Json;
using NUnit.Framework;
using PipelineCommon.Models.BusMessages;
using PipelineCommon.Models.Webhook;

namespace SRPTests;

public class ModelTests
{
    private const string user = "user";
    private const string repo = "repo";
    private const int repoId = 233;
    private const string repoHtmlUrl = "https://content.bibletranslationtools.org/user/repo";
    
    [Test]
    public void TestVerseCountResultFromWACSMessage()
    {
        var message = new WACSMessage()
        {
            User = user,
            Repo = repo,
            RepoId = repoId,
            RepoHtmlUrl = repoHtmlUrl,
        };
        var verseCountResult = new VerseCountingResult(message);
        Assert.AreEqual(user, verseCountResult.User);
        Assert.AreEqual(repo, verseCountResult.Repo);
        Assert.AreEqual(repoId, verseCountResult.RepoId);
        Assert.AreEqual(repoHtmlUrl, verseCountResult.RepoHtmlUrl);
    }

    [Test]
    public void TestRenderingResultFromWACSMessage()
    {
        var message = new WACSMessage()
        {
            User = user,
            Repo = repo,
            RepoId = repoId,
        };
        var renderingResult = new RenderingResultMessage(message);
        Assert.AreEqual(user, renderingResult.User);
        Assert.AreEqual(repo, renderingResult.Repo);
        Assert.AreEqual(repoId, renderingResult.RepoId);
    }

    [Test]
    public void TestRepoAnalysisResultFromWACSMessage()
    {
        var message = new WACSMessage()
        {
            User = user,
            Repo = repo,
            RepoId = repoId,
        };
        var analysisResult = new RepoAnalysisResult(message);
        Assert.AreEqual(user, analysisResult.User);
        Assert.AreEqual(repo, analysisResult.Repo);
        Assert.AreEqual(repoId, analysisResult.RepoId);
    }

    [TestCase("{\"private\": true}", true)]
    [TestCase("{\"private\": false}", false)]
    [TestCase("{}", false)]
    public void TestRepositoryPrivateDeserializesFromGiteaPayload(string json, bool expected)
    {
        var repository = JsonSerializer.Deserialize<Repository>(json);
        Assert.AreEqual(expected, repository.Private);
    }

    [TestCase(false, "push", null, true)]
    [TestCase(false, "repository", "created", true)]
    [TestCase(false, "repository", "deleted", true)]
    [TestCase(true, "push", null, false)]
    [TestCase(true, "repository", "created", false)]
    [TestCase(true, "repository", "deleted", true)]
    public void TestWebhookOnlyForwardsDeletesForPrivateRepos(bool isPrivate, string eventType, string action, bool expected)
    {
        var webhookEvent = new WebhookEvent
        {
            action = action,
            repository = new Repository { Private = isPrivate }
        };
        Assert.AreEqual(expected, ScriptureRenderingPipeline.Webhook.ShouldForward(eventType, webhookEvent));
    }
}
