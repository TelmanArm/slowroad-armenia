namespace SlowRoad;

// Bound from the "Site" config section. BaseUrl is the public origin used for
// absolute links (canonical, Open Graph, JSON-LD). It comes from config rather
// than the request's Host header, which the client controls.
public class SiteOptions
{
    public string BaseUrl { get; set; } = "";

    // BaseUrl without a trailing slash, so it can be joined with a path that
    // starts with one.
    public string Origin => BaseUrl.TrimEnd('/');
}
