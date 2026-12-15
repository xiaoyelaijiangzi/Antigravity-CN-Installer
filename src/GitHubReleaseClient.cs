using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;

namespace AntigravityCNInstaller
{
    public class ReleaseInfo
    {
        public string TagName;
        public string ReleasePageUrl;
        public bool Exists;
        public bool ExplicitlySupportsClient;
        public string AppAsarUrl;
        public string Sha256SumsUrl;
        public string ExpectedSha256;
        public List<string> AvailableTags = new List<string>();
        public string ErrorMessage;
    }

    public static class GitHubReleaseClient
    {
        private const string RepoSlug = "antigravity-cn-community/Antigravity-Chinese-Localization";
        private const string BaseGitHubUrl = "https://github.com/" + RepoSlug;

        static GitHubReleaseClient()
        {
            ServicePointManager.SecurityProtocol =
                SecurityProtocolType.Tls12 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;
        }

        private static HttpClient CreateHttpClient()
        {
            HttpClientHandler handler = new HttpClientHandler();
            handler.UseProxy = true;
            handler.Proxy = WebRequest.GetSystemWebProxy();
            if (handler.Proxy != null)
            {
                handler.Proxy.Credentials = CredentialCache.DefaultCredentials;
            }
            handler.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;

            HttpClient client = new HttpClient(handler);
            client.Timeout = TimeSpan.FromSeconds(30);
            client.DefaultRequestHeaders.TryAddWithoutValidation(
                "User-Agent", "AntigravityCNInstaller/1.0 (+https://github.com)");
            return client;
        }

        public static ReleaseInfo FindReleaseForVersion(string clientVersion)
        {
            ReleaseInfo result = new ReleaseInfo();
            string tag = "v" + clientVersion.Trim();
            result.TagName = tag;
            result.ReleasePageUrl = BaseGitHubUrl + "/releases/tag/" + tag;

            using (HttpClient http = CreateHttpClient())
            {
                try
                {
                    HttpResponseMessage tagResp = http.GetAsync(result.ReleasePageUrl).Result;
                    if (tagResp.StatusCode == HttpStatusCode.NotFound)
                    {
                        result.Exists = false;
                        result.AvailableTags = FetchRecentTags(http);
                        result.ErrorMessage = string.Format(
                            "GitHub Releases 中未找到与本机版本 {0} 匹配的发布标签 ({1})。", clientVersion, tag);
                        return result;
                    }

                    tagResp.EnsureSuccessStatusCode();
                    string tagHtml = tagResp.Content.ReadAsStringAsync().Result;
                    result.Exists = true;

                    // Verify release notes or title explicitly reference the client version
                    string plainText = Regex.Replace(tagHtml, "<[^>]+>", " ");
                    plainText = Regex.Replace(plainText, @"\s+", " ");
                    result.ExplicitlySupportsClient =
                        plainText.IndexOf(clientVersion, StringComparison.OrdinalIgnoreCase) >= 0;

                    // Fetch expanded_assets fragment where GitHub renders download links
                    string expandedUrl = BaseGitHubUrl + "/releases/expanded_assets/" + tag;
                    string assetsHtml = tagHtml;
                    HttpResponseMessage expResp = http.GetAsync(expandedUrl).Result;
                    if (expResp.IsSuccessStatusCode)
                    {
                        assetsHtml = expResp.Content.ReadAsStringAsync().Result;
                    }

                    string pattern = string.Format(
                        @"href=""([^""]*releases/download/{0}/([^""]+))""", Regex.Escape(tag));
                    MatchCollection matches = Regex.Matches(assetsHtml, pattern);
                    foreach (Match m in matches)
                    {
                        string relUrl = m.Groups[1].Value;
                        string fileName = m.Groups[2].Value;
                        string fullUrl = relUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                            ? relUrl
                            : "https://github.com" + relUrl;

                        if (string.Equals(fileName, "app.asar", StringComparison.OrdinalIgnoreCase))
                        {
                            result.AppAsarUrl = fullUrl;
                        }
                        else if (string.Equals(fileName, "SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase))
                        {
                            result.Sha256SumsUrl = fullUrl;
                        }
                    }

                    if (string.IsNullOrEmpty(result.AppAsarUrl))
                    {
                        result.ErrorMessage = string.Format(
                            "Release {0} 中未找到 app.asar 资产文件。", tag);
                        return result;
                    }

                    if (!string.IsNullOrEmpty(result.Sha256SumsUrl))
                    {
                        string sumsText = http.GetStringAsync(result.Sha256SumsUrl).Result;
                        result.ExpectedSha256 = ParseSha256ForFile(sumsText, "app.asar");
                    }

                    if (string.IsNullOrEmpty(result.ExpectedSha256))
                    {
                        result.ErrorMessage = string.Format(
                            "未能从 Release {0} 的 SHA256SUMS.txt 中解析到 app.asar 的校验和。", tag);
                        return result;
                    }

                    return result;
                }
                catch (Exception ex)
                {
                    result.Exists = false;
                    result.ErrorMessage = "查询 GitHub Releases 失败: " + GetInnermostMessage(ex);
                    return result;
                }
            }
        }

        private static List<string> FetchRecentTags(HttpClient http)
        {
            List<string> tags = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string html = http.GetStringAsync(BaseGitHubUrl + "/releases").Result;
                MatchCollection matches = Regex.Matches(html, @"releases/tag/([^""'<>\s]+)");
                foreach (Match m in matches)
                {
                    string t = m.Groups[1].Value;
                    if (!seen.Contains(t))
                    {
                        seen.Add(t);
                        tags.Add(t);
                        if (tags.Count >= 10)
                        {
                            break;
                        }
                    }
                }
            }
            catch
            {
                // Ignore fallback failure
            }
            return tags;
        }

        private static string ParseSha256ForFile(string sumsContent, string targetFileName)
        {
            if (string.IsNullOrEmpty(sumsContent))
            {
                return null;
            }
            string[] lines = sumsContent.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                Match m = Regex.Match(lines[i].Trim(), @"^([0-9a-fA-F]{64})\s+\*?(.+)$");
                if (m.Success)
                {
                    string hash = m.Groups[1].Value.ToUpperInvariant();
                    string file = m.Groups[2].Value.Trim();
                    if (string.Equals(file, targetFileName, StringComparison.OrdinalIgnoreCase))
                    {
                        return hash;
                    }
                }
            }
            return null;
        }

        public static void DownloadFileWithProgress(string url, string destinationPath)
        {
            string dir = Path.GetDirectoryName(destinationPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string partPath = destinationPath + ".part";
            if (File.Exists(partPath))
            {
                File.Delete(partPath);
            }

            using (HttpClient http = CreateHttpClient())
            {
                http.Timeout = TimeSpan.FromMinutes(10);
                using (HttpResponseMessage resp = http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).Result)
                {
                    resp.EnsureSuccessStatusCode();
                    long? totalBytes = resp.Content.Headers.ContentLength;

                    using (Stream input = resp.Content.ReadAsStreamAsync().Result)
                    using (FileStream output = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        byte[] buffer = new byte[81920];
                        long totalRead = 0;
                        int lastPercent = -1;
                        int read;
                        while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            output.Write(buffer, 0, read);
                            totalRead += read;

                            if (totalBytes.HasValue && totalBytes.Value > 0)
                            {
                                int percent = (int)((totalRead * 100L) / totalBytes.Value);
                                if (percent != lastPercent && (percent % 5 == 0 || percent == 100))
                                {
                                    lastPercent = percent;
                                    Console.Write(string.Format(
                                        "\r  下载进度: {0,3}% ({1:F2} / {2:F2} MB)   ",
                                        percent,
                                        totalRead / (1024.0 * 1024.0),
                                        totalBytes.Value / (1024.0 * 1024.0)));
                                }
                            }
                            else
                            {
                                Console.Write(string.Format("\r  已下载: {0:F2} MB   ", totalRead / (1024.0 * 1024.0)));
                            }
                        }
                    }
                    Console.WriteLine();
                }
            }

            if (File.Exists(destinationPath))
            {
                File.Delete(destinationPath);
            }
            File.Move(partPath, destinationPath);
        }

        private static string GetInnermostMessage(Exception ex)
        {
            while (ex.InnerException != null)
            {
                ex = ex.InnerException;
            }
            return ex.Message;
        }
    }
}
