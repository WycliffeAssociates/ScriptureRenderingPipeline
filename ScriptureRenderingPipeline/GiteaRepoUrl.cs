using System;

namespace ScriptureRenderingPipeline
{
    /// <summary>
    /// The host, owner and name of a repository taken from its url
    /// </summary>
    internal record GiteaRepoUrl(string Host, string User, string Repo)
    {
        /// <summary>
        /// Parses a repository url like https://host/user/repo or https://host/user/repo.git
        /// </summary>
        /// <param name="url">The repository url</param>
        /// <returns>The parsed url or null if it isn't a repository url</returns>
        public static GiteaRepoUrl Parse(string url)
        {
            url = url.TrimEnd('/');
            if (url.EndsWith(".git"))
            {
                url = url.Substring(0, url.Length - 4);
            }

            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            {
                return null;
            }

            var segments = uri.AbsolutePath.Trim('/').Split('/');
            if (segments.Length < 2 || string.IsNullOrEmpty(segments[0]) || string.IsNullOrEmpty(segments[1]))
            {
                return null;
            }

            return new GiteaRepoUrl(uri.Host, segments[0], segments[1]);
        }
    }
}
