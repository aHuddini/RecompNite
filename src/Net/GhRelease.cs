using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace RecompNite.Net
{
    public class GhRelease
    {
        [JsonProperty("tag_name")] public string TagName { get; set; }
        [JsonProperty("name")] public string Name { get; set; }
        [JsonProperty("body")] public string Body { get; set; }
        [JsonProperty("published_at")] public DateTime? PublishedAt { get; set; }
        [JsonProperty("prerelease")] public bool Prerelease { get; set; }
        [JsonProperty("draft")] public bool Draft { get; set; }
        [JsonProperty("assets")] public List<GhAsset> Assets { get; set; } = new List<GhAsset>();
    }

    public class GhAsset
    {
        [JsonProperty("name")] public string Name { get; set; }
        [JsonProperty("browser_download_url")] public string BrowserDownloadUrl { get; set; }
        [JsonProperty("size")] public long Size { get; set; }
        // GitHub's own checksum of the file, "sha256:<hex>"; null on files uploaded before it kept one
        [JsonProperty("digest")] public string Digest { get; set; }
    }
}
