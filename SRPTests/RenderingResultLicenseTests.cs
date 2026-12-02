using System;
using System.Text.Json;
using NUnit.Framework;
using PipelineCommon.Helpers;
using PipelineCommon.Models.BusMessages;
using PipelineCommon.Models.ResourceContainer;
using ScriptureRenderingPipelineWorker;
using ScriptureRenderingPipelineWorker.Models;

namespace SRPTests;

public class RenderingResultLicenseTests
{
    private static JsonElement RenderedMessageJson(ResourceContainer container)
    {
        var input = new RendererInput { ResourceContainer = container };
        var result = RenderingTrigger.CreateSuccessfulResultMessage(new WACSMessage(), DateTime.UtcNow, input,
            RepoType.Bible, null);
        var json = JsonSerializer.Serialize(result, WorkerJsonContext.Default.RenderingResultMessage);
        return JsonDocument.Parse(json).RootElement;
    }

    [Test]
    public void LicenseIsTrimmedRights()
    {
        var container = new ResourceContainer { dublin_core = new DublinCore { rights = "  CC BY-SA 4.0 \n" } };

        var json = RenderedMessageJson(container);

        Assert.AreEqual("CC BY-SA 4.0", json.GetProperty("License").GetString());
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void BlankRightsSerializesExplicitNullLicense(string rights)
    {
        var container = new ResourceContainer { dublin_core = new DublinCore { rights = rights } };

        var json = RenderedMessageJson(container);

        Assert.AreEqual(JsonValueKind.Null, json.GetProperty("License").ValueKind);
    }

    [Test]
    public void MissingContainerSerializesExplicitNullLicense()
    {
        Assert.AreEqual(JsonValueKind.Null, RenderedMessageJson(null).GetProperty("License").ValueKind);
        Assert.AreEqual(JsonValueKind.Null,
            RenderedMessageJson(new ResourceContainer()).GetProperty("License").ValueKind);
    }
}
