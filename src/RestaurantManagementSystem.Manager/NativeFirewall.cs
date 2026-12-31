using System.IO;
using RestaurantManagementSystem.Operations.Core;

namespace RestaurantManagementSystem.Manager;

public partial class NetworkWindow
{
    private const string RuleTitle = "Restaurant System Manager (LAN 8080)";
    private const string LegacyMarker = "Restaurant System Manager LAN v1";
    private const string Marker = "Restaurant System Manager LAN v2";

    private static dynamic Com(string name) => Activator.CreateInstance(Type.GetTypeFromProgID(name, true)!)!;

    private static IEnumerable<Link> PhysicalLinks()
    {
        dynamic provider = Com("WbemScripting.SWbemLocator").ConnectServer(".", @"root\StandardCimv2");
        foreach (dynamic nic in provider.ExecQuery("SELECT * FROM MSFT_NetAdapter WHERE HardwareInterface = TRUE AND InterfaceOperationalStatus = 1"))
        {
            int index = checked((int)nic.InterfaceIndex);
            string name = nic.Name;
            var profiles = new List<int>();
            foreach (dynamic profile in provider.ExecQuery($"SELECT * FROM MSFT_NetConnectionProfile WHERE InterfaceIndex = {index}"))
                profiles.Add((int)profile.NetworkCategory);
            foreach (dynamic entry in provider.ExecQuery($"SELECT * FROM MSFT_NetIPAddress WHERE InterfaceIndex = {index} AND AddressFamily = 2 AND AddressState = 4 AND SkipAsSource = FALSE"))
            {
                string ip = entry.IPAddress;
                var subnet = LanPolicy.Network(ip, (int)entry.PrefixLength);
                if (subnet != null) yield return new Link(ip, subnet, name, profiles is [1], index);
            }
        }
    }

    private static (string Status, string Bound) InspectRules(object collection)
    {
        // Windows Firewall COM uses the display name for removal. Reject duplicates, including legacy rules.
        using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
            @"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\FirewallRules")
            ?? throw new IOException();
        var legacy = key.GetValue("RMS-Restaurant-LAN-8080") != null;
        var matches = new List<dynamic>();
        foreach (dynamic rule in (dynamic)collection)
            if (string.Equals((string)rule.Name, RuleTitle, StringComparison.OrdinalIgnoreCase) ||
                (string?)rule.Description is Marker or LegacyMarker) matches.Add(rule);
        if (matches.Count == 0 && !legacy) return ("Absent", "");
        if (matches.Count != 1 || matches[0].Name != RuleTitle || matches[0].Description != (legacy ? LegacyMarker : Marker))
            return ("Conflict", "");
        string bound = matches[0].LocalAddresses;
        return ("Present", bound.Split('/')[0]);
    }

    internal static bool HasFirewallRule() => InspectRules((object)Com("HNetCfg.FwPolicy2").Rules).Status != "Absent";

    // Docker Desktop may have its own allow rule from its first-run prompt. If it covers public networks
    // or any remote address, port 8080 is reachable beyond the RMS subnet rule.
    private static bool BroadDockerRule(object collection)
    {
        foreach (dynamic rule in (dynamic)collection)
        {
            string app = rule.ApplicationName ?? "";
            if (!(bool)rule.Enabled || (int)rule.Direction != 1 || (int)rule.Action != 1 ||
                !app.EndsWith("com.docker.backend.exe", StringComparison.OrdinalIgnoreCase)) continue;
            if (((int)rule.Profiles & 4) != 0) return true;
        }
        return false;
    }

    private static Snapshot ReadNetwork()
    {
        var links = PhysicalLinks().ToArray();
        try
        {
            var rules = (object)Com("HNetCfg.FwPolicy2").Rules;
            var state = InspectRules(rules);
            bool broad;
            try { broad = BroadDockerRule(rules); } catch { broad = false; }
            return new(links, state.Status, state.Bound, broad);
        }
        catch { return new(links, "Unknown", ""); }
    }

    internal static void ConfigureFirewall(string[] args)
    {
        dynamic rules = Com("HNetCfg.FwPolicy2").Rules;
        if (args is ["--lan-firewall", "Remove"] && InspectRules((object)rules).Status == "Present")
        {
            rules.Remove(RuleTitle);
            if (InspectRules((object)rules).Status != "Absent") throw new IOException();
            return;
        }
        if (args is not ["--lan-firewall", "Allow", var ip, var subnet, var index]) throw new InvalidDataException();
        var link = PhysicalLinks().Single(l => l.Ip == ip && l.Subnet == subnet &&
            l.Index.ToString(System.Globalization.CultureInfo.InvariantCulture) == index);
        dynamic rule = Com("HNetCfg.FWRule");
        PopulateRule(link, (object)rule);
        if (InspectRules((object)rules).Status != "Absent") throw new InvalidDataException();
        rules.Add(rule);
        if (InspectRules((object)rules) != ("Present", ip)) throw new IOException();
    }

    internal static void PopulateRule(Link link, dynamic rule)
    {
        if (!LanPolicy.SafeAdapter(link.Adapter, link.Private)) throw new InvalidDataException();
        rule.Name = RuleTitle;
        rule.Description = Marker;
        rule.Protocol = 6;
        rule.LocalPorts = "8080";
        rule.LocalAddresses = link.Ip;
        rule.RemoteAddresses = link.Subnet;
        rule.Interfaces = new object[] { link.Adapter };
        rule.Profiles = 2;
        rule.Direction = 1;
        rule.Action = 1;
        rule.EdgeTraversal = false;
        rule.Enabled = true;
    }
}
