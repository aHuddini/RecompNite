namespace RecompNite.Net
{
    public class FetchResult
    {
        public string Body { get; set; }
        // served from disk, whether fresh, revalidated by a 304 or stale
        public bool FromCache { get; set; }
        // the server could not be reached or refused, so this is an older copy
        public bool Stale { get; set; }
    }
}
