using System;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using BMachine.UI.Services;
using Xunit;

namespace BMachine.UI.RegressionTests;

public sealed class PhoneTransferTests
{
    private static string NewTempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "bm-phone-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    [Fact]
    public async Task PhoneTransferServesPageAndRoundTripsFilesAndNotes()
    {
        if (!OperatingSystem.IsWindows()) return;
        var dir = NewTempDir();
        var service = PhoneTransferService.Current;
        var previous = service.DataDirectoryOverride;
        service.Stop();
        service.DataDirectoryOverride = dir;
        try
        {
            var url = service.Start();
            Assert.False(string.IsNullOrWhiteSpace(url));
            var local = new UriBuilder(url) { Host = "127.0.0.1" }.Uri;
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };

            var page = await http.GetStringAsync(local);
            Assert.Contains("BMachine Transfer", page);
            Assert.Contains("api/state", await http.GetStringAsync(new Uri(local, "app.js")));

            var source = Path.Combine(dir, "contoh.txt");
            await File.WriteAllTextAsync(source, "halo dari desktop");
            var added = service.AddToShelf(source);
            Assert.Equal("contoh.txt", added);

            var state = await http.GetStringAsync(new Uri(local, "api/state"));
            using (var doc = JsonDocument.Parse(state))
                Assert.Contains("contoh.txt", state);

            var download = await http.GetByteArrayAsync(new Uri(local, "api/download?name=contoh.txt"));
            Assert.Equal("halo dari desktop", Encoding.UTF8.GetString(download));

            var upload = await http.PostAsync(new Uri(local, "api/upload?name=dari-hp.txt"),
                new ByteArrayContent(Encoding.UTF8.GetBytes("halo dari HP")));
            Assert.True(upload.IsSuccessStatusCode);
            Assert.Equal("halo dari HP", await File.ReadAllTextAsync(Path.Combine(dir, "phone-transfer", "inbox", "dari-hp.txt")));

            var note = await http.PostAsync(new Uri(local, "api/notes"),
                new StringContent("link https://example.com", Encoding.UTF8, "text/plain"));
            Assert.True(note.IsSuccessStatusCode);
            Assert.Contains(service.ListNotes(), n => n.Text == "link https://example.com");

            var dropped = NewTempDir();
            try
            {
                service.DataDirectoryOverride = dropped;
                var droppedFile = Path.Combine(dropped, "laporan.pdf");
                await File.WriteAllTextAsync(droppedFile, "%PDF-1.4");
                Assert.True(AgentBridgeCli.TryRun(new[] { "agent", "drop", droppedFile }, dropped, out var exit));
                Assert.Equal(0, exit);
                Assert.True(File.Exists(Path.Combine(dropped, "phone-transfer", "shelf", "laporan.pdf")));
            }
            finally { try { Directory.Delete(dropped, true); } catch { } }
        }
        finally
        {
            service.Stop();
            service.DataDirectoryOverride = previous;
            try { Directory.Delete(dir, true); } catch { }
        }
    }
}
