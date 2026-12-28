using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using BMachine.UI.Models.MantraData;
using BMachine.UI.Services.MantraData;
using BMachine.UI.ViewModels;
using Xunit;

namespace BMachine.UI.RegressionTests;

/// <summary>
/// Integrasi Robot ke Mantra Data: pengiriman ber-gerbang lewat dispatcher mock
/// (tanpa proses Photoshop nyata), satu batch per eksekusi, Lanjut Batch menunggu
/// operator, dan kirim live gagal-aman sebelum pemetaan ketat JSX terbukti.
/// </summary>
public sealed class MantraDataRobotDispatchTests : IDisposable
{
    private readonly string _root;
    private readonly MantraDataViewModel _vm;

    public MantraDataRobotDispatchTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "mantra-robot-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        Directory.CreateDirectory(Path.Combine(_root, "psd"));
        Directory.CreateDirectory(Path.Combine(_root, "foto"));
        _vm = new MantraDataViewModel();
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { /* best effort */ }
    }

    private static TableDataRow Row(string name) => new() { ["Nama"] = name, ["Kelas"] = "5A" };

    private (PairSourceSheet Sheet, string[] Photos, string[] Psds) Fixture(int students, int duplicateStudentNo = -1)
    {
        var rows = new List<TableDataRow>();
        var photos = new List<string>();
        var psds = new List<string>();
        for (int i = 1; i <= students; i++)
        {
            var name = $"Siswa {i:00}";
            if (i == duplicateStudentNo) name = "Siswa 01"; // nama ganda → wajib manual
            rows.Add(Row(name));
            photos.Add(Touch(Path.Combine("foto", $"{name}.jpg")));
            psds.Add(Touch(Path.Combine("psd", $"{name}.psd")));
        }
        var sheet = new PairSourceSheet("Kelas A", 0, rows, new[] { "Nama", "Kelas" }, new[] { "Nama" });
        return (sheet, photos.ToArray(), psds.ToArray());
    }

    private string Touch(string relative)
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "x");
        return path;
    }

    private MockRobotDispatcher AttachMock()
    {
        var mock = new MockRobotDispatcher();
        _vm.UseRobotDispatcher(mock);
        return mock;
    }

    private RobotBatchState SeedSession(int students, RobotMode mode, int? batchCount, int duplicateStudentNo = -1)
    {
        var (sheet, photos, psds) = Fixture(students, duplicateStudentNo);
        var plan = PairingPlan.Build(new[] { sheet }, photos, psds);
        _vm.RobotPsdFolder = Path.Combine(_root, "psd");
        _vm.RobotPhotoFolder = Path.Combine(_root, "foto");
        var rowMap = sheet.Rows
            .Select((r, i) => (r, i))
            .ToDictionary(x => new PairRowIdentity(sheet.Name, 0, x.i + 1).ToString(), x => x.r);
        RobotBatchState? state = null;
        if (mode == RobotMode.Bagi)
        {
            Assert.Equal(students, plan.GetReadyRows().Count);
            state = RobotBatchState.FromPlan(plan, mode, batchCount, null);
        }
        else
        {
            state = RobotBatchState.FromPlan(plan, mode);
        }
        _vm.SetRobotSession(plan, state, rowMap);
        return state;
    }

    private static RobotBatchState StateOf(MantraDataViewModel vm) =>
        (RobotBatchState)typeof(MantraDataViewModel).GetField("_robotBatchState",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(vm)!;

    private sealed class FailVerifyVm : MantraDataViewModel
    {
        public override bool VerifyRobotStrictMapping() => false;
    }

    private sealed class PassVerifyVm : MantraDataViewModel
    {
        private readonly Func<string, string, string, Task<ProcessReport>> _runner;
        public PassVerifyVm(Func<string, string, string, Task<ProcessReport>> runner) => _runner = runner;
        public override bool VerifyRobotStrictMapping() => true;
        protected override IRobotDispatcher CreateLiveDispatcher() => new RobotPhotoshopDispatcher(_runner);
    }

    [Fact]
    public async Task MockDispatch_SendsOnlyCurrentBatch_AndNeverTwice()
    {
        var state = SeedSession(students: 5, mode: RobotMode.Bagi, batchCount: 2);
        var mock = AttachMock();
        Assert.Equal(2, state.TotalBatches);

        // Batch 1: 3 baris (51+50 style pembagian: 5 → 3+2).
        await _vm.RunRobotBatchCommand.ExecuteAsync(null);
        var sent = mock.Sent;
        Assert.Single(sent);
        Assert.Equal(3, sent[0].RowNames.Count);
        Assert.Equal("Batch 1/2", sent[0].BatchLabel);

        // Batch sukses otomatis ditandai selesai (anti kirim ganda): Lanjut Batch kini sah.
        Assert.True(state.CurrentBatchIsDone);
        _vm.AdvanceRobotBatchCommand.Execute(null);
        Assert.Equal(1, state.CurrentBatchIndex);

        // Batch 2: hanya 2 baris tersisa yang dikirim.
        await _vm.RunRobotBatchCommand.ExecuteAsync(null);
        sent = mock.Sent;
        Assert.Equal(2, sent.Count);
        Assert.Equal(2, sent[1].RowNames.Count);
        Assert.Equal(5, mock.TotalRowsSent);

        // Semua batch habis: eksekusi lagi tidak mengirim apa pun lagi.
        await _vm.RunRobotBatchCommand.ExecuteAsync(null);
        Assert.Equal(2, mock.Sent.Count);
    }

    [Fact]
    public async Task MockDispatch_BatchIsMarkedDoneOnlyAfterSuccessfulSend()
    {
        var state = SeedSession(students: 4, mode: RobotMode.Bagi, batchCount: 2);
        var mock = AttachMock();
        mock.FailNextSend = true;

        await _vm.RunRobotBatchCommand.ExecuteAsync(null);
        Assert.False(state.CurrentBatchIsDone); // gagal → batch TIDAK ditandai selesai
        Assert.False(state.CanAdvance);

        await _vm.RunRobotBatchCommand.ExecuteAsync(null); // kirim ulang batch yang sama
        Assert.True(state.CurrentBatchIsDone);
        Assert.Equal(1, mock.Sent.Count);       // hanya satu pengiriman berhasil
    }

    [Fact]
    public async Task LiveDispatch_FailsClosed_WhenNotArmed()
    {
        SeedSession(students: 3, mode: RobotMode.Semua, batchCount: null);
        // Dispatcher live TANPA arm → RunRobotBatch menolak; tidak ada proses Photoshop.
        _vm.UseRobotDispatcher(new RobotPhotoshopDispatcher((json, psd, foto) =>
            Task.FromResult(new ProcessReport { Done = true })));
        await _vm.RunRobotBatchCommand.ExecuteAsync(null);
        Assert.Contains("not armed", _vm.RobotStatusText, StringComparison.OrdinalIgnoreCase);
        var state = StateOf(_vm);
        Assert.False(state.CurrentBatchIsDone);
    }

    [Fact]
    public void LiveDispatch_FailsClosed_WhenEnvelopeHasUnpairedRow()
    {
        var fields = new Dictionary<string, string> { ["NAMA"] = "Tanpa Psd" };
        var envelope = new RobotDispatchEnvelope("Batch 1/1",
            new[] { new RobotDispatchRow(fields, Path.Combine(_root, "foto", "Siswa 01.jpg"), "") },
            Path.Combine(_root, "psd"), Path.Combine(_root, "foto"));
        var dispatcher = new RobotPhotoshopDispatcher((json, psd, foto) =>
            Task.FromResult(new ProcessReport { Done = true }));
        var result = dispatcher.SendAsync(envelope).GetAwaiter().GetResult();
        Assert.False(result.Ok);
        Assert.Contains(result.Errors, e => e.Contains("tanpa PSD eksplisit", StringComparison.Ordinal));
    }

    [Fact]
    public async Task LiveDispatch_WithProvenGate_SendsPerBatchViaMockRunner()
    {
        var state = SeedSession(students: 5, mode: RobotMode.Bagi, batchCount: 2);
        var seen = new List<(string Json, int Rows)>();
        var vm = new PassVerifyVm((json, psd, foto) =>
        {
            seen.Add((json, System.Text.Json.JsonDocument.Parse(File.ReadAllText(json)).RootElement
                .GetProperty("rows").GetArrayLength()));
            return Task.FromResult(new ProcessReport { Done = true, RowsProcessed = seen[^1].Rows });
        });
        vm.RobotPsdFolder = _vm.RobotPsdFolder;
        vm.RobotPhotoFolder = _vm.RobotPhotoFolder;
        var plan = (PairingPlan)typeof(MantraDataViewModel).GetField("_robotPlan",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(_vm)!;
        var rowMap = plan.Rows.ToDictionary(r => r.Identity.ToString(),
            r => Row(r.RawName));
        vm.SetRobotSession(plan, state, rowMap);
        vm.EnableRobotLiveDispatchCommand.Execute(null);
        Assert.True(vm.RobotLiveDispatchArmed);

        await vm.RunRobotBatchCommand.ExecuteAsync(null);
        Assert.Single(seen);
        Assert.Equal(3, seen[0].Rows);

        vm.MarkRobotBatchDoneCommand.Execute(null);
        vm.AdvanceRobotBatchCommand.Execute(null);
        await vm.RunRobotBatchCommand.ExecuteAsync(null);
        Assert.Equal(2, seen.Count);
        Assert.Equal(2, seen[1].Rows);

        // Payload selalu membawa pasangan eksplisit _MATCHED_PSD_FILE per baris (peta ketat JSX).
        foreach (var (jsonPath, _) in seen)
        {
            var payload = System.Text.Json.JsonDocument.Parse(File.ReadAllText(jsonPath)).RootElement;
            foreach (var row in payload.GetProperty("rows").EnumerateArray())
                Assert.False(string.IsNullOrEmpty(row.GetProperty("_MATCHED_PSD_FILE").GetString()));
        }
    }

    [Fact]
    public void EnableLiveDispatch_WhenStrictMappingUnprovenStaysFailClosed()
    {
        var vm = new FailVerifyVm(); // JSX/bridge ketat tidak terbukti di mesin uji
        var mock = new MockRobotDispatcher();
        vm.UseRobotDispatcher(mock);
        vm.EnableRobotLiveDispatchCommand.Execute(null);
        Assert.False(vm.RobotLiveDispatchArmed);
        Assert.IsType<MockRobotDispatcher>(vm.RobotDispatcher);
    }

    [Fact]
    public void StrictMappingVerifier_RejectsMissingFilesAndMarkers()
    {
        Assert.False(RobotPhotoshopDispatcher.StrictMappingVerified(null));
        Assert.False(RobotPhotoshopDispatcher.StrictMappingVerified(Path.Combine(_root, "tidak-ada.jsx")));
        Assert.False(RobotPhotoshopDispatcher.BridgeStrictFlagVerified(""));
        var fakeJsx = Touch("fake.jsx");
        Assert.False(RobotPhotoshopDispatcher.StrictMappingVerified(fakeJsx));
    }

    [AvaloniaFact]
    public void OpenRobotPlanWindow_DoesNotCrashHeadless()
    {
        _vm.OpenRobotPlanWindowCommand.Execute(null);
        Assert.True(true); // dialog terbuka tanpa crash di host headless
    }

    [Fact]
    public void ProductionJsx_StillCarriesStrictMapping()
    {
        // Gerbang live: JSX produksi wajib masih memakai pemetaan ketat
        // (pasangan eksplisit _MATCHED_PSD_FILE, fallback nama dimatikan).
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        string? jsx = null;
        for (int i = 0; i < 8 && dir is not null && jsx is null; i++)
        {
            var candidate = Path.Combine(dir.FullName, "Scripts", "bdater_process.jsx");
            if (File.Exists(candidate)) jsx = candidate;
            dir = dir.Parent;
        }
        Assert.NotNull(jsx);
        Assert.True(RobotPhotoshopDispatcher.StrictMappingVerified(jsx),
            "bdater_process.jsx kehilangan pemetaan ketat — kirim live harus tetap terkunci.");
        Assert.True(RobotPhotoshopDispatcher.StrictMappingVerified(ResolveJsxPathViaVm()),
            "ResolveJsxPath VM tidak menemukan JSX produksi.");
    }

    private static string? ResolveJsxPathViaVm()
    {
        var method = typeof(MantraDataViewModel).GetMethod("ResolveJsxPath",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        return (string?)method!.Invoke(null, null);
    }

    [Fact]
    public void ConflictsRequireManualPick_AndRejectSharedAsset()
    {
        // Nama ganda: "Siswa 01" dua baris → keduanya blokir, siap hanya 1 baris.
        var (sheet, photos, psds) = Fixture(3, duplicateStudentNo: 2);
        var plan = PairingPlan.Build(new[] { sheet }, photos, psds);
        var report = plan.BuildReport();
        Assert.Equal(2, report.Conflicts.Count);
        Assert.Equal(1, report.ReadyCount);

        // Aset yang sama untuk dua baris → ditolak (aturan eksplisit Dater).
        var dupRows = plan.Rows.Where(r => r.Status == PairRowStatus.DuplicateName).ToList();
        plan.AssignPhoto(dupRows[0].Identity, photos[0]);
        Assert.Throws<PairingConflictException>(() => plan.AssignPhoto(dupRows[1].Identity, photos[0]));
    }
}
