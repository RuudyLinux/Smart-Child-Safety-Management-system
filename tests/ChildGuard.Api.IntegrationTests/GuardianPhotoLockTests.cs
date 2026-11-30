using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ChildGuard.Api.Controllers;
using ChildGuard.Api.IntegrationTests.Infrastructure;
using ChildGuard.Application.DTOs;
using Microsoft.EntityFrameworkCore;

namespace ChildGuard.Api.IntegrationTests;

/// <summary>
/// Only the school office changes a guardian's profile photo and face photos. The guardian's own routes refuse every
/// change with one plain message and leave stored photos and faces untouched; reading still works.
/// </summary>
public class GuardianPhotoLockTests : IClassFixture<ApiFactory>
{
    private const string Message = "Photos and face photos are managed by the school office. Please ask the school office to update them.";

    private readonly ApiFactory _api;
    public GuardianPhotoLockTests(ApiFactory api) => _api = api;

    private static MultipartFormDataContent PngForm()
    {
        var data = new byte[256];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(data, 0);
        var file = new ByteArrayContent(data);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        return new MultipartFormDataContent { { file, "file", "photo.png" } };
    }

    private static async Task AssertRefusedAsync(HttpResponseMessage r)
    {
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        var body = await r.Content.ReadFromJsonAsync<Dictionary<string, string>>(Json.Options);
        Assert.Equal(Message, body!["message"]);
    }

    [Fact]
    public void TheMessageIsTheOneTheAppsShow() => Assert.Equal(Message, GuardianMeController.OfficeManagesPhotos);

    [Fact]
    public async Task EveryChangeRoute_IsRefused_AndNothingIsStored()
    {
        var child = await _api.NewChildAsync(withFace: false);
        var guardian = _api.GuardianClient(child.GuardianId);

        await AssertRefusedAsync(await guardian.PostAsync("/api/me/photo", PngForm()));
        await AssertRefusedAsync(await guardian.DeleteAsync("/api/me/photo"));
        await AssertRefusedAsync(await guardian.PostAsJsonAsync("/api/me/face-registration", new RegisterFaceRequest("aW1hZ2U="), Json.Options));
        await AssertRefusedAsync(await guardian.PostAsJsonAsync("/api/me/face-references/analyze", new AnalyzeImageRequest("aW1hZ2U=", "registration"), Json.Options));
        await AssertRefusedAsync(await guardian.PostAsJsonAsync("/api/me/face-references", new AddFaceReferenceRequest("aW1hZ2U="), Json.Options));
        await AssertRefusedAsync(await guardian.DeleteAsync("/api/me/face-references/1"));

        await using var db = _api.NewDb();
        Assert.False(await db.GuardianPhotos.AnyAsync(p => p.GuardianId == child.GuardianId));
        Assert.False(await db.GuardianFaceReferences.AnyAsync(r => r.GuardianId == child.GuardianId && r.IsActive));
        Assert.Null((await db.Guardians.AsNoTracking().Include(g => g.FaceData).SingleAsync(g => g.GuardianId == child.GuardianId)).FaceData);
    }

    [Fact]
    public async Task AnOfficePhoto_CanBeRead_ButNotRemovedByTheGuardian()
    {
        var child = await _api.NewChildAsync(withFace: false);
        var admin = await _api.AdminClientAsync();
        (await admin.PostAsync($"/api/guardians/{child.GuardianId}/photo", PngForm())).EnsureSuccessStatusCode();
        var guardian = _api.GuardianClient(child.GuardianId);

        Assert.Equal(HttpStatusCode.OK, (await guardian.GetAsync("/api/me/photo")).StatusCode);
        await AssertRefusedAsync(await guardian.DeleteAsync("/api/me/photo"));

        await using var db = _api.NewDb();
        Assert.True(await db.GuardianPhotos.AnyAsync(p => p.GuardianId == child.GuardianId));
    }

    [Fact]
    public async Task AnOfficeFacePhoto_StaysActive_WhenTheGuardianTriesToRemoveIt()
    {
        var child = await _api.NewChildAsync(withFace: false);
        var admin = await _api.AdminClientAsync();
        // The first face photo becomes the primary face; the second is stored as a reference.
        for (var i = 0; i < 2; i++)
        {
            _api.Face.NextDuplicateOf = null;
            (await admin.PostAsJsonAsync($"/api/guardians/{child.GuardianId}/face-references", new AddFaceReferenceRequest("aW1hZ2U="), Json.Options))
                .EnsureSuccessStatusCode();
        }
        await using var db = _api.NewDb();
        var reference = await db.GuardianFaceReferences.SingleAsync(r => r.GuardianId == child.GuardianId);

        await AssertRefusedAsync(await _api.GuardianClient(child.GuardianId).DeleteAsync($"/api/me/face-references/{reference.Id}"));

        await using var after = _api.NewDb();
        Assert.True((await after.GuardianFaceReferences.FindAsync(reference.Id))!.IsActive);
    }
}
