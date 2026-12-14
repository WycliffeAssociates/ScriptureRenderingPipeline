using System;
using System.IO;
using System.Threading.Tasks;
using System.Net;
using System.Linq;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Azure;
using PipelineCommon.Models.Webhook;
using Azure.Messaging.ServiceBus;
using PipelineCommon.Models.BusMessages;
using System.Text.Json;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Configuration;

namespace ScriptureRenderingPipeline
{
	public class Webhook
	{
		private readonly ServiceBusClient _serviceBusClient;
		private readonly ILogger<Webhook> _log;
		private readonly string _allowedDomain;

		public Webhook(ILogger<Webhook> logger, IAzureClientFactory<ServiceBusClient> serviceBusClientFactory, IConfiguration config)
		{
			_log = logger;
			_serviceBusClient = serviceBusClientFactory.CreateClient("ServiceBusClient");
			_allowedDomain = config["AllowedDomain"];
		}

		[Function("Webhook")]
		public async Task<HttpResponseData> RunAsync(
			[HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "webhook")] HttpRequestData req,
			FunctionContext context)
		{
			_log.LogInformation("Starting webhook");
			var requestBody = await new StreamReader(req.Body).ReadToEndAsync();
			WebhookEvent webhookEvent = null;
			try
			{
				webhookEvent = JsonSerializer.Deserialize(requestBody, PipelineJsonContext.Default.WebhookEvent);
			}
			catch (Exception ex)
			{
				_log.LogError(ex, "Error deserializing webhook request");
			}

			// validate

			if (webhookEvent == null)
			{
				return await CreateBadRequestResponseAsync(req, "Invalid webhook request");
			}

#if DEBUG
			var eventType = "push";
#else
			var eventType = "unknown";
#endif


			if (req.Headers.TryGetValues("X-GitHub-Event", out var eventValues))
			{
				eventType = eventValues.FirstOrDefault() ?? eventType;
			}

			if (!string.IsNullOrEmpty(_allowedDomain))
			{
				try
				{
					var url = new Uri(webhookEvent.repository.HtmlUrl);
					if (url.Host != _allowedDomain)
					{
						_log.LogError("Webhooks for {Domain} are not allowed", url.Host);
						return await CreateBadRequestResponseAsync(req, "Webhooks for this domain are not allowed");
					}
				}
				catch (Exception ex)
				{
					_log.LogError(ex, "Error validating domain");
					return await CreateBadRequestResponseAsync(req, "Invalid url");
				}
			}

			if (!ShouldForward(eventType, webhookEvent))
			{
				_log.LogInformation("Skipping {Event}:{Action} for private repository {RepoName}", eventType, webhookEvent.action, webhookEvent.repository.FullName);
				var skippedResponse = req.CreateResponse(HttpStatusCode.OK);
				await skippedResponse.WriteStringAsync("Private repository, skipping");
				return skippedResponse;
			}

			_log.LogInformation("Handling {Event}:{Action} for {RepoName}", eventType, webhookEvent.action, webhookEvent.repository.FullName);

			var message = new WACSMessage()
			{
				EventType = eventType,
				RepoHtmlUrl = webhookEvent.repository.HtmlUrl,
				Repo = webhookEvent.repository.Name,
				User = webhookEvent.repository.Owner.Username,
				RepoId = webhookEvent.repository.Id,
				Action = webhookEvent.action,
				DefaultBranch = webhookEvent.repository.default_branch,
				Topics = webhookEvent.repository.Topics,
				RepoSizeInKB = webhookEvent.repository.Size
			};
			if (webhookEvent.commits != null && webhookEvent.commits.Length > 0)
			{
				message.LatestCommit = new SimplifiedCommit()
				{
					Hash = webhookEvent.commits[0].Id,
					Message = webhookEvent.commits[0].Message,
					Timestamp = webhookEvent.commits[0].Timestamp,
					Username = webhookEvent.commits[0].Committer.Username,
					Url = webhookEvent.commits[0].Url
				};
				message.LastCommitId = webhookEvent.commits[0].Id;
			}

			await using var sender = _serviceBusClient.CreateSender("WACSEvent");
			await sender.SendMessageAsync(CreateMessage(message));

			var response = req.CreateResponse(HttpStatusCode.OK);
			return response;
		}
		
		/// <summary>
		/// Trigger a merge
		/// </summary>
		/// <param name="req">Incoming http request</param>
		/// <param name="context">Function context</param>
		/// <returns>Http response for the result of the webhook</returns>
		[Function("MergeWebhook")]
		public async Task<HttpResponseData> MergeWebhookAsync(
			[HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "merge")] HttpRequestData req,
			FunctionContext context)
		{
			var requestBody = await new StreamReader(req.Body).ReadToEndAsync();
			var request = JsonSerializer.Deserialize<MergeRequest>(requestBody, PipelineJsonContext.Default.MergeRequest);
			if (request == null)
			{
				_log.LogError("Invalid merge request");
				return await CreateBadRequestResponseAsync(req, "Invalid merge request");
			}

			await using var sender = _serviceBusClient.CreateSender("MergeRequest");
			await sender.SendMessageAsync(new ServiceBusMessage(requestBody));
			
			var response = req.CreateResponse(HttpStatusCode.OK);
			return response;
		}


		/// <summary>
		/// Whether an event should be put on the WACSEvent topic. Events for private repos are dropped so nothing
		/// downstream sees them, except repository deletes so anything recorded while the repo was public gets cleaned up.
		/// </summary>
		public static bool ShouldForward(string eventType, WebhookEvent webhookEvent)
		{
			if (!webhookEvent.repository.Private)
			{
				return true;
			}

			return eventType == "repository" && webhookEvent.action == "deleted";
		}

		private static ServiceBusMessage CreateMessage(WACSMessage input)
		{
			var json = JsonSerializer.Serialize(input, PipelineJsonContext.Default.WACSMessage);
			var message = new ServiceBusMessage(json)
			{
				ContentType = "application/json"
			};
			message.ApplicationProperties.Add("EventType", input.EventType);
			message.ApplicationProperties.Add("Action", input.Action);
			return message;
		}

		private static async Task<HttpResponseData> CreateBadRequestResponseAsync(HttpRequestData req, string message)
		{
			var badResponse = req.CreateResponse(HttpStatusCode.BadRequest);
			await badResponse.WriteStringAsync(message);
			return badResponse;
		}
	}
}
