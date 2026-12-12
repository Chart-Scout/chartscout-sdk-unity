using System.Collections.Generic;

/// <summary>
/// One of the app's cross-promotion promos for its store, set up on the app's Usage &amp; crashes page in ChartScout
/// (Cross-promo tab). Get them with <see cref="ChartScout.GetPromos"/> or <see cref="ChartScout.PickPromo"/>.
/// </summary>
public sealed class ChartScoutPromo
{
    internal ChartScoutPromo(string id, string url, double weight, int width, int height, IReadOnlyDictionary<int, string> images)
    {
        Id = id;
        Url = url;
        Weight = weight;
        Width = width;
        Height = height;
        Images = images;
    }

    /// <summary>The promo's label in ChartScout: what to pass to PromoShown and PromoTapped.</summary>
    public string Id { get; }

    /// <summary>
    /// Where a tap goes (a store page or a website). The SDK never opens it: your app does, after its parental gate
    /// in a kids app.
    /// </summary>
    public string Url { get; }

    /// <summary>Its share against the other promos when <see cref="ChartScout.PickPromo"/> chooses one.</summary>
    public double Weight { get; }

    /// <summary>Its width in points at scale 1.</summary>
    public int Width { get; }

    /// <summary>Its height in points at scale 1.</summary>
    public int Height { get; }

    /// <summary>The image addresses by scale (1, 2, 4), smallest scale first. See <see cref="ChartScout.PromoImageUrl"/>.</summary>
    public IReadOnlyDictionary<int, string> Images { get; }
}
