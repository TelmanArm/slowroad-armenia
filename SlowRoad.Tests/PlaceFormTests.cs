using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using SlowRoad.Data;

namespace SlowRoad.Tests;

// The new-place form posted through the real app, as a browser does. Calling
// PlacesController.Create directly once hid that the form had no Slug field,
// so every save failed validation with no message shown.
public class PlaceFormTests : IClassFixture<TestAppFactory>
{
    private const string Email = "placeform@test.local";
    private const string Password = "Test-Passw0rd!";

    private readonly TestAppFactory _factory;

    public PlaceFormTests(TestAppFactory factory)
    {
        _factory = factory;

        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        if (users.FindByEmailAsync(Email).GetAwaiter().GetResult() is null)
        {
            var user = new IdentityUser { UserName = Email, Email = Email, EmailConfirmed = true };
            var created = users.CreateAsync(user, Password).GetAwaiter().GetResult();
            Assert.True(created.Succeeded, string.Join(", ", created.Errors.Select(e => e.Description)));
        }
    }

    private async Task<HttpClient> LoggedInClient()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var login = await LoginForm.PostAsync(client, Email, Password);
        Assert.Equal(HttpStatusCode.Found, login.StatusCode);
        return client;
    }

    // Fetch /Places/Create and post it back with the name filled in and the
    // web address left as rendered (empty, as with scripts off).
    private static async Task<HttpResponseMessage> SubmitNewPlace(HttpClient client, string name)
    {
        var form = await client.GetAsync("/Places/Create");
        form.EnsureSuccessStatusCode();
        var html = await form.Content.ReadAsStringAsync();

        Assert.Matches("""<input[^>]*name="Slug""", html);
        var token = Regex.Match(html,
            """name="__RequestVerificationToken"[^>]*value="([^"]+)""").Groups[1].Value;

        return await client.PostAsync("/Places/Create", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Name"] = name,
            ["Slug"] = "",
            ["__RequestVerificationToken"] = token,
        }));
    }

    [Fact] // the form creates a place, with its slug made from the name
    public async Task NewPlaceForm_CreatesPlace()
    {
        var response = await SubmitNewPlace(await LoggedInClient(), "Tatev Monastery");

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Single(db.Places, p => p.Slug == "tatev-monastery" && p.Name == "Tatev Monastery");
    }

    [Fact] // a clash comes back as a visible message, not a silent re-render
    public async Task NewPlaceForm_DuplicateShowsError()
    {
        var client = await LoggedInClient();
        await SubmitNewPlace(client, "Noravank");

        var response = await SubmitNewPlace(client, "Noravank");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("is already used", WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()));
    }
}
