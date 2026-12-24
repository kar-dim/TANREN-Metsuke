using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Reactive;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using QRCoder;
using ReactiveUI;
using TANREN_Metsuke.Services;

namespace TANREN_Metsuke.ViewModels;

// view model for the sync page. The server only runs while the page is open, with a new token and certificate every time
public sealed class SyncViewModel : ViewModelBase, IDisposable
{
    private readonly Func<string> getFolder;
    private readonly Func<Task> onSyncCompleted;
    private readonly Func<List<LanAddress>> getAddresses;
    // so we never start and stop the server at the same time
    private readonly SemaphoreSlim refreshGate = new(1);
    private SyncServer? server;
    private string? serverIp;
    private int generation;
    private bool pageOpen;
    private bool disposed;

    internal TimeSpan StopPollInterval { get; init; } = TimeSpan.FromSeconds(1);
    internal SyncServer? Server => server;

    public ReactiveCommand<Unit, Unit> RefreshCommand { get; }

    public List<LanAddress> Addresses { get; private set => this.RaiseAndSetIfChanged(ref field, value); } = [];
    public LanAddress? SelectedAddress { get; set => this.RaiseAndSetIfChanged(ref field, value); }
    public bool IsRefreshing { get; private set => this.RaiseAndSetIfChanged(ref field, value); }
    public Bitmap? QrBitmap { get; private set => this.RaiseAndSetIfChanged(ref field, value); }
    public string StatusText { get; private set => this.RaiseAndSetIfChanged(ref field, value); } = "Finding local network...";
    public string ConnectionInfo { get; private set => this.RaiseAndSetIfChanged(ref field, value); } = "";
    public bool IsReady { get; private set => this.RaiseAndSetIfChanged(ref field, value); }

    public SyncViewModel(Func<string> getFolder, Func<Task> onSyncCompleted, Func<List<LanAddress>>? getAddresses = null)
    {
        this.getFolder = getFolder;
        this.onSyncCompleted = onSyncCompleted;
        this.getAddresses = getAddresses ?? LanAddressDetector.GetAddresses;
        RefreshCommand = ReactiveCommand.CreateFromTask(() => StartServerAsync(restart: true));
        NetworkChange.NetworkAddressChanged += OnNetworkChanged;
    }

    // called when the user opens or leaves the sync page
    public Task SetPageOpenAsync(bool open)
    {
        if (pageOpen == open)
            return Task.CompletedTask;
        pageOpen = open;
        return open ? StartServerAsync(restart: false) : StopServerWhenIdleAsync();
    }

    private async Task StartServerAsync(bool restart)
    {
        await refreshGate.WaitAsync();
        try
        {
            // the server may still be running, if a transfer was going on when the page closed
            if (disposed || !pageOpen || (server != null && !restart))
                return;
            IsRefreshing = true;
            await StopServerAsync();
            var currentGeneration = generation;
            var selectedIp = SelectedAddress?.Ip;
            StatusText = "Finding local network...";
            var found = await Task.Run(getAddresses);
            if (disposed)
                return;
            Addresses = found;
            SelectedAddress = found.FirstOrDefault(a => a.Ip == selectedIp) ?? found.FirstOrDefault();
            if (SelectedAddress is not { } address)
            {
                StatusText = "No local network address found. Connect to Wi-Fi or Ethernet, then refresh.";
                return;
            }
            // making the certificate and the QR code is too slow for the UI thread
            var (started, qr) = await Task.Run(() => CreateServer(address.Ip, currentGeneration));
            if (disposed)
            {
                qr.Dispose();
                started.Dispose();
                return;
            }
            server = started;
            serverIp = address.Ip;
            QrBitmap = qr;
            server.StartAccepting();
            ConnectionInfo = $"{address.AdapterName} - {address.Ip}:{server.Port}";
            StatusText = "Waiting for phone...";
            IsReady = true;
        }
        catch (Exception ex)
        {
            if (!disposed)
                StatusText = $"Could not start sync: {ex.Message}. Refresh to retry.";
        }
        finally
        {
            if (!disposed)
                IsRefreshing = false;
            refreshGate.Release();
        }
    }

    private (SyncServer Server, Bitmap Qr) CreateServer(string ip, int currentGeneration)
    {
        var token = RandomNumberGenerator.GetHexString(32, lowercase: true);
        var certificate = CertificateManager.Create();
        SyncServer? created = null;
        try
        {
            var fingerprint = CertificateManager.Fingerprint(certificate);
            created = new SyncServer(ip, token, certificate, getFolder,
                msg => Dispatcher.UIThread.Post(() =>
                {
                    if (!disposed && generation == currentGeneration)
                        StatusText = msg;
                }),
                // the files on disk changed, reload even if we have a new server by now
                () => Dispatcher.UIThread.Post(async () => await onSyncCompleted()));
            return (created, GenerateQr(ip, created.Port, token, fingerprint));
        }
        catch
        {
            created?.Dispose();
            certificate.Dispose();
            throw;
        }
    }

    // leaving the page never stops a transfer, keep checking until it's done or the page opens again
    private async Task StopServerWhenIdleAsync()
    {
        while (true)
        {
            await refreshGate.WaitAsync();
            try
            {
                if (disposed || pageOpen || server == null)
                    return;
                if (!server.IsTransferActive)
                {
                    await StopServerAsync();
                    return;
                }
            }
            finally { refreshGate.Release(); }
            await Task.Delay(StopPollInterval);
        }
    }

    // only call this while holding the gate
    private async Task StopServerAsync()
    {
        generation++; // ignore late status messages from the old server
        IsReady = false;
        ConnectionInfo = "";
        var oldQr = QrBitmap;
        QrBitmap = null;
        oldQr?.Dispose();
        var oldServer = server;
        server = null;
        serverIp = null;
        if (oldServer != null)
            await Task.Run(oldServer.Dispose);
    }

    private void OnNetworkChanged(object? sender, EventArgs e) => Dispatcher.UIThread.Post(async () =>
    {
        // VPNs, virtual adapters and IPv6 stuff fire this event too, we only care about the address in the QR code
        if (disposed || !IsReady || serverIp is not { } ip || await Task.Run(() => IsAddressAvailable(ip)))
            return;
        if (disposed || !IsReady || serverIp != ip)
            return;
        IsReady = false;
        StatusText = "Network address changed. Refresh the connection and scan the new QR code.";
    });

    private bool IsAddressAvailable(string ip)
    {
        try { return getAddresses().Any(a => a.Ip == ip); }
        catch (NetworkInformationException) { return false; }
    }

    private static Bitmap GenerateQr(string ip, int port, string token, string cert)
    {
        var payload = JsonSerializer.Serialize(new { ip, port, token, cert, protocolVersion = SyncServer.ProtocolVersion });
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.Q);
        using var png = new PngByteQRCode(data);
        using var stream = new MemoryStream(png.GetGraphic(10));
        return new Bitmap(stream);
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        NetworkChange.NetworkAddressChanged -= OnNetworkChanged;
        server?.Dispose();
        server = null;
        QrBitmap?.Dispose();
        RefreshCommand.Dispose();
    }
}
