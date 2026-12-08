#:package Markwardt.ScriptUtilities@0.2.0
#:property TreatWarningsAsErrors=true

// End to end verification: installs the built bundles on a copy of the target system in a QEMU virtual machine without any network,
// checks that what they install works, and uninstalls them again, each alone and all together, with a reboot in between. It also checks
// that unsigned and forged bundles install only when accepted despite the warning, and changed files never.
// Run it from the repository root before shipping a new set of bundles:
//
//   dotnet run Scripts/Verify.cs                          every recipe of Recipes/, with the files in Bundles/
//   dotnet run Scripts/Verify.cs -- git krita             only these bundles (and what they need)
//   dotnet run Scripts/Verify.cs -- --bundles PATH        the bundle files of another folder
//   dotnet run Scripts/Verify.cs -- --keep                leave the work folder (disk image, logs) after a successful run
//
// Needs: the target system in /var/tmp/usb-target/pristine (Scripts/UsbTarget.cs create), the bundles built on this computer (its key
// signs them), sudo, qemu-system-x86_64 with KVM, about 9 GB of free memory and free space in /var/tmp (the script says how much).
// A full run takes about half an hour. Everything it makes is in /var/tmp/bundler-verify; the target system is not changed.
// The checks per bundle are in Scripts/Verify/checks.sh and what the VM does is in Scripts/Verify/guest.sh.

using System.Diagnostics;
using System.Text.Json.Nodes;
using Markwardt.ScriptUtilities;

string work = "/var/tmp/bundler-verify";
string pristine = "/var/tmp/usb-target/pristine";
string[] tooBigAlone = ["gemma", "auto-remote"];
Dictionary<string, string[]> checkNeeds = new() { ["krita"] = ["virtual-testing"], ["ollama"] = ["virtual-testing"] };
string[] rebootChecks = ["ollama", "chroma-db", "gemma", "auto-remote", "a2000"];
string splitOf = "node";

List<string> arguments = [.. Environment.GetCommandLineArgs().Skip(1)];
bool keep = arguments.Remove("--keep");
string bundles = Path.GetFullPath("Bundles");
if (arguments.IndexOf("--bundles") is int option and >= 0 && option + 1 < arguments.Count)
{
    bundles = Path.GetFullPath(arguments[option + 1]);
    arguments.RemoveRange(option, 2);
}

if (!File.Exists("Scripts/Verify/guest.sh"))
{
    Script.Error("run this from the repository root");
    return 1;
}

List<Recipe> recipes = [.. Directory.EnumerateDirectories("Recipes")
    .Select(folder => (Id: Path.GetFileName(folder), Json: JsonNode.Parse(File.ReadAllText(Path.Combine(folder, "recipe.json")))!))
    .Select(recipe => new Recipe(recipe.Json["name"]!.GetValue<string>(), recipe.Id, recipe.Json["order"]?.GetValue<int>() ?? 1000, [.. recipe.Json["requires"]?.AsArray().Select(name => name!.GetValue<string>()) ?? []]))
    .OrderBy(recipe => recipe.Order).ThenBy(recipe => recipe.Name, StringComparer.Ordinal)];
Dictionary<string, Recipe> byName = recipes.ToDictionary(recipe => recipe.Name);
if (arguments.FirstOrDefault(name => !byName.ContainsKey(name)) is string unknown)
{
    Script.Error($"no recipe named {unknown}");
    return 2;
}

List<string> Needs(string name)
{
    List<string> found = [];
    void Add(string needed)
    {
        foreach (string next in byName[needed].Requires)
        {
            Add(next);
        }

        if (!found.Contains(needed))
        {
            found.Add(needed);
        }
    }

    foreach (string needed in byName[name].Requires)
    {
        Add(needed);
    }

    return found;
}

List<string> asked = arguments.Count > 0 ? arguments : [.. recipes.Select(recipe => recipe.Name)];
HashSet<string> wanted = [];
Queue<string> pending = new(asked);
while (pending.TryDequeue(out string? next))
{
    if (wanted.Add(next))
    {
        foreach (string more in byName[next].Requires.Concat(checkNeeds.GetValueOrDefault(next) ?? []))
        {
            pending.Enqueue(more);
        }
    }
}

List<Recipe> selected = [.. recipes.Where(recipe => wanted.Contains(recipe.Name))];

string[] FilesOf(string id)
    => File.Exists(Path.Combine(bundles, $"{id}.bundle")) ? [Path.Combine(bundles, $"{id}.bundle")]
        : Directory.Exists(bundles) ? [.. Directory.EnumerateFiles(bundles, $"{id}.bundle.*").Where(file => Path.GetExtension(file)[1..].All(char.IsAsciiDigit)).Order(StringComparer.Ordinal)] : [];

if (selected.Where(recipe => FilesOf(recipe.Id).Length == 0).Select(recipe => recipe.Id).ToList() is { Count: > 0 } missing)
{
    Script.Error($"not built in {bundles}: {string.Join(", ", missing)}");
    return 1;
}

Dictionary<string, long> sizes = selected.ToDictionary(recipe => recipe.Name, recipe => FilesOf(recipe.Id).Sum(file => new FileInfo(file).Length));
long needed = 15_000_000_000 + (2 * sizes.Values.Sum());
long free = new DriveInfo("/var/tmp").AvailableFreeSpace;
if (free < needed)
{
    Script.Error($"not enough free space in /var/tmp: {free / 1_000_000_000} GB free, {needed / 1_000_000_000} GB needed");
    return 1;
}

if (!File.Exists("/dev/kvm"))
{
    Script.Error("KVM is not available");
    return 1;
}

if ((await Script.Run(false, "sudo", "test", "-f", $"{pristine}/var/lib/dpkg/status")).IsFailure)
{
    Script.Error($"there is no target system in {pristine}: make it with \"dotnet run Scripts/UsbTarget.cs create ISO_FOLDER\"");
    return 1;
}

(await Script.Run(true, "sudo", "sh", "-c", $"mountpoint -q {work}/mnt && umount {work}/mnt; rm -rf --one-file-system {work}")).Verify();
foreach (string folder in (string[])["guest", "results", "app", "split", "mnt"])
{
    Directory.CreateDirectory(Path.Combine(work, folder));
}

(await Script.Run(true, "dotnet", "publish", "App/App.csproj", "-c", "Release", "-o", $"{work}/app")).Verify();
(await Script.Run(true, "sudo", $"{work}/app/Bundler", "key", "export", $"{work}/guest/signing-key.pub.pem", "--bundles", bundles)).Verify();
RunResult listed = await Script.Run(false, "sudo", $"{work}/app/Bundler", "list", "--bundles", bundles);
listed.Verify();
string[] rows = listed.Output.Split('\n');
if (selected.Where(recipe => listed.Output.Contains($"    {recipe.Id}.bundle") || rows.Any(row => row.StartsWith($"{recipe.Id} ", StringComparison.Ordinal) && row.Contains("UNVERIFIED"))).Select(recipe => recipe.Id).ToList() is { Count: > 0 } unusable)
{
    Script.Error($"these files cannot be installed or their signature does not verify here (see \"Bundler list\"), build them again on this computer: {string.Join(", ", unusable)}");
    return 1;
}

foreach (string file in (string[])["guest.sh", "checks.sh", "tamper.py"])
{
    File.Copy(Path.Combine("Scripts", "Verify", file), Path.Combine(work, "guest", file));
}

bool split = selected.Any(recipe => recipe.Name == splitOf) && sizes[splitOf] > 10_000_000 && FilesOf(byName[splitOf].Id).Length == 1;
if (split)
{
    (await Script.Run(true, "split", "-b", "10000000", "--numeric-suffixes=1", "-a", "3", FilesOf(byName[splitOf].Id)[0], $"{work}/split/{byName[splitOf].Id}.bundle.")).Verify();
}

string probe = selected.Where(recipe => recipe.Requires.Count == 0).OrderBy(recipe => sizes[recipe.Name]).First().Id;
string? depended = selected.SelectMany(recipe => recipe.Requires).Select(name => byName[name].Id).FirstOrDefault();
List<string> leaves = [.. selected.Where(recipe => selected.All(other => !other.Requires.Contains(recipe.Name))).Select(recipe => recipe.Name)];
List<string> again = [.. leaves.OrderByDescending(name => name is "node" or "python").Take(2).Select(name => byName[name].Id)];
string Ids(IEnumerable<string> names)
    => string.Join(' ', names.Select(name => byName[name].Id));

List<string> alone = [.. selected.Where(recipe => !tooBigAlone.Contains(recipe.Name) && (arguments.Count == 0 || asked.Contains(recipe.Name))).Select(recipe =>
{
    string[] extra = checkNeeds.GetValueOrDefault(recipe.Name) ?? [];
    string folder = split && recipe.Name == splitOf ? "/mnt/split" : "/mnt/bundles";
    return $"\"{recipe.Name}|{Ids([recipe.Name, .. extra])}|{Ids([recipe.Name, .. extra, .. Needs(recipe.Name)])}|{folder}\"";
})];
File.WriteAllText($"{work}/guest/config.sh", $"""
    ALL="{Ids(selected.Select(recipe => recipe.Name))}"
    NAMES="{string.Join(' ', selected.Select(recipe => recipe.Name))}"
    ALONE=({string.Join(' ', alone)})
    PROBE="{probe}"
    NEEDED="{depended}"
    AGAIN="{string.Join(' ', again)}"
    REBOOT="{string.Join(' ', selected.Select(recipe => recipe.Name).Where(rebootChecks.Contains))}"

    """);

Script.Log("Making the disk of the virtual machine from the target system");
string disk = """
    set -e
    work=$1; pristine=$2
    truncate -s 90G "$work/disk.img"
    mkfs.ext4 -q -F -d "$pristine" "$work/disk.img"
    mount -o loop "$work/disk.img" "$work/mnt"
    trap 'umount "$work/mnt"' EXIT
    root=$work/mnt
    chroot "$root" useradd -m -s /bin/bash tester
    cat > "$root/etc/systemd/system/verify.service" <<'UNIT'
    [Unit]
    Description=Bundle verification
    After=multi-user.target
    [Service]
    Type=oneshot
    ExecStart=/bin/bash -c 'mkdir -p /mnt/v /mnt/results; mount -t 9p -o trans=virtio,version=9p2000.L,msize=1048576,ro guest /mnt/v; mount -t 9p -o trans=virtio,version=9p2000.L results /mnt/results; bash /mnt/v/guest.sh'
    TimeoutStartSec=0
    [Install]
    WantedBy=multi-user.target
    UNIT
    mkdir -p "$root/etc/systemd/system/multi-user.target.wants"
    ln -sf ../verify.service "$root/etc/systemd/system/multi-user.target.wants/verify.service"
    for unit in apt-daily.timer apt-daily-upgrade.timer snapd.service snapd.socket snapd.seeded.service NetworkManager-wait-online.service systemd-networkd-wait-online.service; do
        ln -sf /dev/null "$root/etc/systemd/system/$unit"
    done
    rm -f "$root/usr/sbin/policy-rc.d"
    printf '/dev/vda / ext4 defaults 0 1\n' > "$root/etc/fstab"
    kernel=$(ls "$root"/boot/vmlinuz-* | sort -V | tail -n 1)
    cp "$kernel" "$work/vmlinuz"
    cp "$root/boot/initrd.img-${kernel##*/vmlinuz-}" "$work/initrd.img"
    """;
(await Script.Run(true, "sudo", "bash", "-c", disk, "_", work, pristine)).Verify();

Script.Log($"Testing {selected.Count} bundles in the virtual machine, the console is in {work}/serial.log");
ProcessStartInfo start = new("sudo")
{
    ArgumentList =
    {
        "qemu-system-x86_64", "-enable-kvm", "-cpu", "host", "-m", "9G", "-smp", "8", "-nic", "none", "-display", "none",
        "-serial", $"file:{work}/serial.log", "-kernel", $"{work}/vmlinuz", "-initrd", $"{work}/initrd.img",
        "-append", "root=/dev/vda rw console=ttyS0 systemd.unit=multi-user.target module.sig_enforce=1",
        "-drive", $"file={work}/disk.img,format=raw,if=virtio",
    },
};
foreach ((string tag, string path, bool writable) in new[] { ("guest", $"{work}/guest", false), ("results", $"{work}/results", true), ("bundles", bundles, false), ("split", $"{work}/split", false), ("app", $"{work}/app", false) })
{
    start.ArgumentList.Add("-virtfs");
    start.ArgumentList.Add($"local,path={path},mount_tag={tag},security_model=none,id={tag}{(writable ? string.Empty : ",readonly=on")}");
}

string summary = $"{work}/results/summary.txt";
int shown = 0;
void ShowNew()
{
    string[] lines = File.Exists(summary) ? File.ReadAllLines(summary) : [];
    foreach (string line in lines.Skip(shown))
    {
        Console.WriteLine(line);
    }

    shown = lines.Length;
}

using (Process machine = Process.Start(start)!)
{
    DateTime deadline = DateTime.Now.AddHours(3);
    while (!machine.HasExited && DateTime.Now < deadline)
    {
        await Task.Delay(TimeSpan.FromSeconds(5));
        ShowNew();
    }

    if (!machine.HasExited)
    {
        await Script.Run(false, "sudo", "pkill", "-f", $"{work}/disk.img");
        Script.Error("the virtual machine did not finish within 3 hours");
    }
}

ShowNew();
string[] results = File.Exists(summary) ? File.ReadAllLines(summary) : [];
int passed = results.Count(line => line.StartsWith("PASS ", StringComparison.Ordinal));
int failed = results.Count(line => line.StartsWith("FAIL ", StringComparison.Ordinal) || line.StartsWith("LEFT ", StringComparison.Ordinal));
bool done = results.Contains("== DONE");
if (failed > 0 || !done)
{
    Script.Error($"VERIFICATION FAILED: {passed} passed, {failed} failed or left something behind{(done ? string.Empty : ", and the run did not finish")}. Logs: {work}/results (the work folder is kept)");
    return 1;
}

Script.Log($"VERIFIED: {passed} checks passed.");
if (!keep)
{
    (await Script.Run(true, "sudo", "rm", "-rf", "--one-file-system", work)).Verify();
}

return 0;

/// <summary>What this script needs to know of a recipe.</summary>
internal sealed record Recipe(string Name, string Id, int Order, IReadOnlyList<string> Requires);
