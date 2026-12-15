using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using RhythmBmsViewer.Core.Models;
using RhythmBmsViewer.Core.Services;

namespace RhythmBmsViewer;

public partial class MainWindow : Window
{
    private List<SongEntry> _allSongs = [];
    private List<SongEntry> _filteredSongs = [];
    private List<ChartSlot> _currentSlots = [];
    private SongEntry? _currentSong;
    private ParsedChart? _currentChart;
    private WriteableBitmap? _currentCoverBitmap;
    private string _currentBms = string.Empty;
    private readonly GameKind? _fixedGame;
    private bool _suppressGameChanged = true;

    public MainWindow() : this(null)
    {
    }

    public MainWindow(GameKind? fixedGame)
    {
        _fixedGame = fixedGame;
        InitializeComponent();
        if (fixedGame is { } g)
        {
            GameCombo.IsVisible = false;
            GameCombo.SelectedIndex = g switch
            {
                GameKind.Startrail => 1,
                GameKind.Grc => 2,
                _ => 0
            };
            Title = g switch
            {
                GameKind.Stargazer => "Sixtar Gate: STARGAZER BMS Viewer",
                GameKind.Startrail => "Sixtar Gate: STARTRAIL BMS Viewer",
                GameKind.Grc => "GUNVOLT RECORDS Cychronicle BMS Viewer",
                _ => Title
            };
        }
        else
        {
            GameCombo.SelectedIndex = 0;
        }
        _suppressGameChanged = false;
        ApplyGameDefaultPath();
        _ = ScanAsync();
    }

    private GameKind SelectedGame => _fixedGame ?? GameCombo.SelectedIndex switch
    {
        1 => GameKind.Startrail,
        2 => GameKind.Grc,
        _ => GameKind.Stargazer
    };

    private void ApplyGameDefaultPath()
    {
        PathBox.Text = GameBundleScanner.GetDefaultGamePath(SelectedGame);
        CoverBorder.Width = SelectedGame == GameKind.Startrail ? 256 : 144;
    }

    private void OnGameChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_suppressGameChanged) return;
        ApplyGameDefaultPath();
        _ = ScanAsync();
    }

    private void OnScanClicked(object? sender, RoutedEventArgs e) => _ = ScanAsync();

    private async Task ScanAsync()
    {
        var game = SelectedGame;
        var root = PathBox.Text ?? string.Empty;
        StatusText.Text = "스캔 중...";
        SongList.ItemsSource = null;
        ChartCombo.ItemsSource = null;
        _currentSong = null;
        _currentChart = null;
        _currentCoverBitmap = null;
        _currentBms = string.Empty;
        CoverImage.Source = null;
        NoCoverText.IsVisible = true;
        SongTitleText.Text = "곡을 선택하세요";
        ExportBmsBtn.IsEnabled = false;
        CopyBmsBtn.IsEnabled = false;
        ExportPkgBtn.IsEnabled = false;

        try
        {
            var songs = await Task.Run(() => GameBundleScanner.ScanSongs(game, root));
            _allSongs = songs.ToList();
            ApplyFilter();
            StatusText.Text = $"{_allSongs.Count}곡 발견";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"스캔 실패: {ex.Message}";
        }
    }

    private void OnSearchChanged(object? sender, TextChangedEventArgs e) => ApplyFilter();

    private void ApplyFilter()
    {
        string q = (SearchBox.Text ?? string.Empty).Trim();
        _filteredSongs = string.IsNullOrEmpty(q)
            ? _allSongs
            : _allSongs.Where(s => s.Title.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        SongList.ItemsSource = _filteredSongs.Select(s => s.Title).ToList();
    }

    private async void OnSongSelected(object? sender, SelectionChangedEventArgs e)
    {
        int idx = SongList.SelectedIndex;
        if (idx < 0 || idx >= _filteredSongs.Count) return;

        var song = _filteredSongs[idx];
        _currentSong = song;
        _currentCoverBitmap = null;
        SongTitleText.Text = song.Title;
        ChartCombo.ItemsSource = null;
        CoverImage.Source = null;
        NoCoverText.IsVisible = true;

        try
        {
            var coverTask = Task.Run(() => GameBundleScanner.LoadCoverBgra(song));
            var slotsTask = Task.Run(() => GameBundleScanner.LoadChartSlots(song));
            await Task.WhenAll(coverTask, slotsTask);

            var cover = coverTask.Result;
            if (cover is { } c)
            {
                var wb = new WriteableBitmap(
                    new PixelSize(c.Width, c.Height),
                    new Vector(96, 96),
                    PixelFormat.Bgra8888,
                    AlphaFormat.Unpremul);
                using (var fb = wb.Lock())
                {
                    Marshal.Copy(c.Bgra, 0, fb.Address, Math.Min(c.Bgra.Length, fb.RowBytes * c.Height));
                }
                _currentCoverBitmap = wb;
                CoverImage.Source = wb;
                NoCoverText.IsVisible = false;
            }

            _currentSlots = slotsTask.Result.ToList();
            ChartCombo.ItemsSource = _currentSlots.Select(c2 => c2.Name).ToList();
            if (_currentSlots.Count > 0)
                ChartCombo.SelectedIndex = 0;
        }
        catch (Exception ex)
        {
            StatusText.Text = $"로드 실패: {ex.Message}";
        }
    }

    private async void OnChartSelected(object? sender, SelectionChangedEventArgs e)
    {
        int songIdx = SongList.SelectedIndex;
        int chartIdx = ChartCombo.SelectedIndex;
        if (songIdx < 0 || songIdx >= _filteredSongs.Count) return;
        if (chartIdx < 0 || chartIdx >= _currentSlots.Count) return;

        var song = _filteredSongs[songIdx];
        var slot = _currentSlots[chartIdx];
        StatusText.Text = $"{song.Title} / {slot.Name} 읽는 중...";

        try
        {
            var chart = await Task.Run(() => GameBundleScanner.LoadChart(song, slot));
            string bms = await Task.Run(() => BmsExporter.ToBms(chart, song.Title));
            _currentChart = chart;
            _currentBms = bms;

            ChartInfoText.Text =
                $"BPM {chart.InitialBpm:0.##}  |  노트 {chart.Notes.Count} (탭 {chart.TapCount}, 롱 {chart.HoldCount})  |  길이 {chart.DurationSec:0.0}초  |  레인 {chart.LaneNames.Count}";
            BmsPreviewBox.Text = bms;
            RawPreviewBox.Text = chart.RawPreviewText;
            ExportBmsBtn.IsEnabled = true;
            CopyBmsBtn.IsEnabled = true;
            ExportPkgBtn.IsEnabled = true;
            StatusText.Text = "로드 완료";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"차트 파싱 실패: {ex.Message}";
        }
    }

    private async void OnExportBmsClicked(object? sender, RoutedEventArgs e)
    {
        if (_currentChart == null || string.IsNullOrEmpty(_currentBms)) return;
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "BMS 파일 저장",
            SuggestedFileName = $"{_currentChart.SongId}_{_currentChart.ChartName}.bms",
            DefaultExtension = "bms",
        });
        if (file == null) return;
        await using var stream = await file.OpenWriteAsync();
        await using var writer = new StreamWriter(stream);
        await writer.WriteAsync(_currentBms);
        StatusText.Text = $"저장됨: {file.Name}";
    }

    private async void OnCopyBmsClicked(object? sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_currentBms) || Clipboard == null) return;
        await Clipboard.SetTextAsync(_currentBms);
        StatusText.Text = "BMS 텍스트를 클립보드에 복사했습니다.";
    }

    private async void OnExportPackageClicked(object? sender, RoutedEventArgs e)
    {
        if (_currentSong == null || _currentSlots.Count == 0) return;

        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "추출할 상위 폴더 선택",
            AllowMultiple = false
        });
        if (folders.Count == 0) return;
        string? parentDir = folders[0].TryGetLocalPath();
        if (string.IsNullOrEmpty(parentDir)) return;

        var song = _currentSong;
        var slots = _currentSlots.ToList();
        var coverBmp = _currentCoverBitmap;
        StatusText.Text = $"{song.Title} 추출 중 (ogg + 커버 + BMS)...";

        try
        {
            string outDir = Path.Combine(parentDir, song.Id);
            Directory.CreateDirectory(outDir);

            int bmsSaved = 0;
            bool audioSaved = false;
            await Task.Run(() =>
            {
                var audio = GameBundleScanner.ExtractAudioBytes(song);
                if (audio is { } a)
                {
                    File.WriteAllBytes(Path.Combine(outDir, $"music.{a.Ext}"), a.Bytes);
                    audioSaved = true;
                }

                foreach (var slot in slots)
                {
                    var chart = GameBundleScanner.LoadChart(song, slot);
                    string bms = BmsExporter.ToBms(chart, song.Title);
                    File.WriteAllText(Path.Combine(outDir, $"{slot.Name}.bms"), bms, new System.Text.UTF8Encoding(false));
                    bmsSaved++;
                }
            });

            if (coverBmp != null)
            {
                await using var fs = File.Create(Path.Combine(outDir, "cover.png"));
                coverBmp.Save(fs);
            }

            StatusText.Text = $"추출 완료: {outDir} (BMS {bmsSaved}개, 오디오 {(audioSaved ? "O" : "X")}, 커버 {(coverBmp != null ? "O" : "X")})";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"추출 실패: {ex.Message}";
        }
    }
}
