using System;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;
using Microsoft.AspNetCore.WebUtilities;
using PipelineCommon.Helpers;

namespace ScriptureRenderingPipeline
{
    public class CheckRepoExists
    {
        private readonly GiteaClientFactory _giteaClientFactory;

        public CheckRepoExists(GiteaClientFactory giteaClientFactory)
        {
            _giteaClientFactory = giteaClientFactory;
        }

        [Function("CheckRepoExists")]
        public async Task<HttpResponseData> CheckRepoAsync(
            [HttpTrigger(AuthorizationLevel.Anonymous, "get", "post", Route = "api/CheckRepoExists")] HttpRequestData req,
            FunctionContext context)
        {
            var log = context.GetLogger("CheckRepoExists");
            var query = QueryHelpers.ParseQuery(req.Url.Query);
            if (!query.TryGetValue("url", out var urlValue))
            {
                log.LogError("CheckRepoExists called without url");
                return await CreateResultAsync(req, false);
            }

            var repoUrl = GiteaRepoUrl.Parse(urlValue.ToString());
            if (repoUrl == null)
            {
                log.LogWarning("CheckRepoExists called with an invalid url {Url}", urlValue.ToString());
                return await CreateResultAsync(req, false);
            }

            try
            {
                var giteaClient = _giteaClientFactory.CreateClient(repoUrl.Host);
                // An empty repo has no default branch to download so it doesn't count as existing,
                // and we fetch with the service account so private repos must not be revealed
                var repository = await giteaClient.GetRepository(repoUrl.User, repoUrl.Repo);
                return await CreateResultAsync(req, repository is { Empty: false, Private: false });
            }
            catch (Exception ex) when (ex is InvalidOperationException or HttpRequestException)
            {
                log.LogError(ex, "Error checking if {User}/{Repo} exists on {Host}", repoUrl.User, repoUrl.Repo, repoUrl.Host);
                return await CreateResultAsync(req, false);
            }
        }

        private static async Task<HttpResponseData> CreateResultAsync(HttpRequestData req, bool exists)
        {
            var response = req.CreateResponse(HttpStatusCode.OK);
            await response.WriteAsJsonAsync(exists);
            return response;
        }
    }
}
