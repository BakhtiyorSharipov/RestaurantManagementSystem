using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using QRCoder;

namespace RestaurantManagementSystem.Manager;

public partial class NetworkWindow : Window
{
    internal sealed record Link(string Ip, string Subnet, string Adapter, bool Private, int Index)
    {
        public string Label => $"{Adapter}    {Ip}    •    {(Private ? "Private" : "Check Windows profile")}";
    }
    private sealed record Snapshot(Link[] Links, string Rule, string Bound);
    private string _bound = "";
    private static readonly (string Route, string Hint)[] Devices =
    [
        ("cashier", "Sign in with a Cashier account. Test adding an item to the cart."),
        ("kitchen", "Sign in with a Cook account. Check that a test order arrives."),
        ("hall", "Open full screen on the customer display. No employee password is in this link."),
        ("admin", "Use the owner's Admin account on a trusted staff device.")
    ];
    private bool _busy, _again, _closing;
    private int _revision;
    private Link? _last;
    private string _rule = "Unknown";
    private bool _reachable;

    public NetworkWindow()
    {
        InitializeComponent();
        Device.SelectedIndex = 0;
        Loaded += async (_, _) =>
        {
            NetworkChange.NetworkAddressChanged += Changed;
            await Scan();
        };
        Closed += (_, _) =>
        {
            _closing = true;
            _revision++;
            NetworkChange.NetworkAddressChanged -= Changed;
        };
    }

    private void Changed(object? sender, EventArgs args) => Dispatcher.InvokeAsync(async () => await Scan());
    private async void Refresh(object sender, RoutedEventArgs args) => await Scan();

    private static async Task<string> Run(string mode, Link? link = null)
    {
        // No adapter names, paths or user input are interpolated into the elevated command.
        var preamble = mode switch
        {
            "Read" => "$mode='Read'",
            "Remove" => "$mode='Remove'",
            "Allow" when link is { Private: true } && IPAddress.TryParse(link.Ip, out var ip)
                && System.Text.RegularExpressions.Regex.IsMatch(link.Subnet, @"\A[0-9.]+/[0-9]{1,2}\z")
                => $"$mode='Allow';$ip='{ip}';$subnet='{link.Subnet}';$index={link.Index}",
            _ => throw new InvalidOperationException()
        };
        using var reader = new StreamReader(typeof(NetworkWindow).Assembly.GetManifestResourceStream("lan-firewall.ps1")!);
        var command = Convert.ToBase64String(Encoding.Unicode.GetBytes(preamble + "\n" + reader.ReadToEnd()));
        var write = mode != "Read";
        var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
            "-NoProfile -NonInteractive -EncodedCommand " + command)
        {
            WorkingDirectory = Environment.SystemDirectory, CreateNoWindow = true,
            UseShellExecute = write, WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardOutput = !write, RedirectStandardError = !write
        };
        if (write) info.Verb = "runas";
        else info.StandardOutputEncoding = Encoding.UTF8;
        using var process = Process.Start(info) ?? throw new IOException();
        var output = write ? Task.FromResult("") : process.StandardOutput.ReadToEndAsync();
        var errors = write ? Task.CompletedTask : process.StandardError.BaseStream.CopyToAsync(Stream.Null);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try { await process.WaitForExitAsync(write ? CancellationToken.None : timeout.Token); }
        catch (OperationCanceledException) { if (!process.HasExited) process.Kill(); throw; }
        await errors;
        if (process.ExitCode != 0) throw new IOException();
        return await output;
    }

    private async Task Scan()
    {
        if (_closing) return;
        if (_busy) { _again = true; return; }
        _busy = true;
        Reload.IsEnabled = Adapters.IsEnabled = Allow.IsEnabled = Remove.IsEnabled = false;
        Adapters.ItemsSource = null;
        State.Text = "Checking physical adapters and TCP 8080…";
        Firewall.Text = "";
        try
        {
            var data = JsonSerializer.Deserialize<Snapshot>(await Run("Read")) ?? throw new IOException();
            _rule = data.Rule;
            _bound = data.Bound;
            Adapters.ItemsSource = data.Links;
            var match = data.Links.FirstOrDefault(x => x.Index == _last?.Index && x.Ip == _last.Ip);
            if (_last != null && match != _last)
                Change.Text = $"Network changed since {_last.Ip}. Recheck the firewall rule and refresh device bookmarks.";
            Adapters.SelectedItem = match ?? (data.Links.Length == 1 ? data.Links[0] : null);
            if (Adapters.SelectedItem == null)
                State.Text = data.Links.Length == 0 ? "No usable private IPv4 address. Connect Ethernet or Wi-Fi to the staff router." : "Select the adapter connected to the staff router.";
        }
        catch
        {
            _rule = "Unknown";
            State.Text = "Could not inspect Windows networking. Check adapter access and refresh.";
        }
        finally
        {
            _busy = false;
            Reload.IsEnabled = Adapters.IsEnabled = true;
            Buttons();
            if (_again) { _again = false; await Scan(); }
        }
    }

    private void Buttons()
    {
        Allow.IsEnabled = !_busy && _reachable && Adapters.SelectedItem is Link { Private: true } && _rule is "Absent" or "Unknown";
        Remove.IsEnabled = !_busy && _rule is "Present" or "Unknown";
        Firewall.Text = _rule switch
        {
            "Present" when _bound.Length > 0 && Adapters.SelectedItem is Link chosen && chosen.Ip != _bound =>
                $"The RMS rule points to {_bound}. Review this change, remove the old rule and allow the new subnet.",
            "Present" => "An RMS rule exists. If the network changed, remove it and allow the new subnet. Test from another device.",
            "Absent" => "No RMS rule found. Only allow access on a trusted Windows Private network.",
            "Conflict" => "This rule name belongs to another configuration. Ask an administrator to review it.",
            _ => "Rule status unavailable. Administrator approval is required to check and apply changes."
        };
    }

    private async void SelectAdapter(object sender, SelectionChangedEventArgs e)
    {
        var revision = ++_revision;
        _reachable = false;
        Buttons();
        RenderDevice();
        if (Adapters.SelectedItem is not Link link) return;
        _last = link;
        State.Text = "Checking the restaurant page locally…";
        try
        {
            using var http = new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false })
                { Timeout = TimeSpan.FromSeconds(4) };
            using var response = await http.GetAsync($"http://{link.Ip}:8080/", HttpCompletionOption.ResponseHeadersRead);
            if (revision != _revision) return;
            _reachable = response.StatusCode == HttpStatusCode.OK;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException) { }
        if (revision != _revision) return;
        State.Text = !_reachable ? "Page unavailable on this address. Check Manager service health, then refresh." :
            !link.Private ? "Only on trusted staff Wi-Fi or Ethernet, open Windows Settings > Network & internet > Properties, select Private, then Refresh. Keep public or guest networks Public." :
            $"Page responds locally on {link.Subnet}. Access from another device is unverified.";
        Buttons();
        RenderDevice();
    }

    private void ShowDevice(object sender, SelectionChangedEventArgs e) => RenderDevice();

    internal static BitmapImage Generate(string url)
    {
        using var data = QRCodeGenerator.GenerateQrCode(url, QRCodeGenerator.ECCLevel.M);
        using var qr = new PngByteQRCode(data);
        using var stream = new MemoryStream(qr.GetGraphic(8));
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }

    private void RenderDevice()
    {
        Code.Source = null;
        Copy.IsEnabled = false;
        Address.Text = "";
        if (Device.SelectedIndex < 0) return;
        var device = Devices[Device.SelectedIndex];
        Instructions.Text = device.Hint;
        if (!_reachable || Adapters.SelectedItem is not Link { Private: true } link) return;
        Address.Text = $"http://{link.Ip}:8080/{device.Route}";
        Copy.IsEnabled = true;
        Code.Source = Generate(Address.Text);
    }

    private void CopyLink(object sender, RoutedEventArgs e)
    {
        try { Clipboard.SetText(Address.Text); Result.Text = "Link copied."; }
        catch { Result.Text = "Select the address and copy it manually."; }
    }

    private async void ChangeRule(object sender, RoutedEventArgs e)
    {
        if (_busy || sender is not Button { IsEnabled: true }) return;
        var link = Adapters.SelectedItem as Link;
        var add = sender == Allow;
        var prompt = add
            ? $"Allow inbound TCP 8080 from ALL devices on {link!.Subnet} to {link.Ip} on {link.Adapter} (Private only)?\n\nContinue only if guests are isolated. This exposes the entire restaurant website over unencrypted HTTP."
            : "Remove the RMS inbound TCP 8080 rule? Other rules will remain unchanged. Restaurant devices may lose access.";
        if (MessageBox.Show(this, prompt, "Confirm firewall change", MessageBoxButton.YesNo,
            MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes || _busy || (add && link != Adapters.SelectedItem as Link)) return;
        _busy = true;
        IsEnabled = false;
        try
        {
            await Run(add ? "Allow" : "Remove", link);
            Result.Text = add ? "Rule added. Test from another device." : "RMS rule removed. Other rules may still allow access.";
        }
        catch { Result.Text = "Change not confirmed. Check administrator permission, the Private profile and existing rules."; }
        finally
        {
            _busy = _again = false;
            IsEnabled = true;
            await Scan();
        }
    }
}
