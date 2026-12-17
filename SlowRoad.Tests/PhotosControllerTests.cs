using System.Net;
using Microsoft.Extensions.DependencyInjection;
using SlowRoad.Data;
using SlowRoad.Models;

namespace SlowRoad.Tests;

// The public image endpoint: /photos/{id}/{width}. A draft's photos must 404
// like its page does, or the sequential ids leak them.
public class PhotosControllerTests : IClassFixture<TestAppFactory>
{
    private readonly TestAppFactory _factory;
    private readonly int _publishedPhotoId;
    private readonly int _draftPhotoId;

    public PhotosControllerTests(TestAppFactory factory)
    {
        _factory = factory;

        // Seed one published and one draft place, each with a photo stored at
        // 700 and 1400 (once).
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        _publishedPhotoId = Seed(db, "photo-test-published", isPublished: true);
        _draftPhotoId = Seed(db, "photo-test-draft", isPublished: false);
    }

    private static int Seed(AppDbContext db, string slug, bool isPublished)
    {
        var existing = db.Photos.SingleOrDefault(p => p.Item.Slug == slug);
        if (existing is not null)
            return existing.Id;

        var photo = new Photo { Alt = slug, SortOrder = 0 };
        photo.Files.Add(new PhotoFile { Width = 700, ContentType = "image/jpeg", Bytes = new byte[] { 1, 2, 3 } });
        photo.Files.Add(new PhotoFile { Width = 1400, ContentType = "image/png", Bytes = new byte[] { 4, 5, 6, 7 } });

        var place = new Place { Name = slug, Slug = slug, IsPublished = isPublished };
        place.Photos.Add(photo);
        db.Places.Add(place);
        db.SaveChanges();
        return photo.Id;
    }

    [Fact] // a published photo at a stored width is served with its own type
    public async Task PublishedPhoto_ExistingWidth_ReturnsImage()
    {
        var client = _factory.CreateClient();
        var response = await client.GetAsync($"/photos/{_publishedPhotoId}/700");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/jpeg", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(new byte[] { 1, 2, 3 }, await response.Content.ReadAsByteArrayAsync());
    }

    [Fact] // a width with no row falls back to the widest stored one
    public async Task PublishedPhoto_MissingWidth_FallsBackToWidest()
    {
        var client = _factory.CreateClient();
        var response = await client.GetAsync($"/photos/{_publishedPhotoId}/1000");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(new byte[] { 4, 5, 6, 7 }, await response.Content.ReadAsByteArrayAsync());
    }

    [Fact] // a draft's photo is a 404, not a 403 that would confirm the id
    public async Task DraftPhoto_ExistingWidth_Returns404()
    {
        var client = _factory.CreateClient();
        var response = await client.GetAsync($"/photos/{_draftPhotoId}/700");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact] // the widest-width fallback must not leak a draft either
    public async Task DraftPhoto_MissingWidth_Returns404()
    {
        var client = _factory.CreateClient();
        var response = await client.GetAsync($"/photos/{_draftPhotoId}/1000");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact] // an id that isn't there is a 404
    public async Task UnknownPhoto_Returns404()
    {
        var client = _factory.CreateClient();
        var response = await client.GetAsync("/photos/999999/700");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
