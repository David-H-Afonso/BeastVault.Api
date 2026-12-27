using System.Net.Http.Json;
using BeastVault.Api.Contracts;
using BeastVault.Api.Domain.Entities;
using BeastVault.Api.Infrastructure;
using BeastVault.Api.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BeastVault.Api.Tests;

public sealed class FileCleanupTests(HouseholdApiFactory factory) : IClassFixture<HouseholdApiFactory>
{
    [Fact]
    public async Task An_empty_folder_keeps_the_records_and_a_missing_file_still_removes_its_own()
    {
        var response = await factory.CreateClient().PostAsJsonAsync("/auth/register", new { username = "keeper", password = "1" });
        var userId = (await response.Content.ReadFromJsonAsync<LoginResponse>())!.UserId;
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Files.Add(new FileEntity { UserId = userId, Sha256 = "gone", FileName = "gone.pk9", Format = "pk9", StoredPath = "gone.pk9" });
        await db.SaveChangesAsync();
        var watcher = scope.ServiceProvider.GetRequiredService<FileWatcherService>();

        Assert.NotEmpty((await watcher.ScanAndImportNewFilesAsync()).Errors);
        Assert.True(await db.Files.AnyAsync(file => file.Sha256 == "gone"));

        await factory.WritePokemonFileAsync(userId, "other.pk9", [1, 2, 3]);
        await watcher.ScanAndImportNewFilesAsync();
        Assert.False(await db.Files.AnyAsync(file => file.Sha256 == "gone"));
    }
}
