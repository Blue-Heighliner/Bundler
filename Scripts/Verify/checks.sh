# One function per recipe, c_<name> with - as _, that checks inside the test VM that what the bundle installs works. It runs after
# the bundle and its requirements are installed. sh_check runs as root, t_check as the user "tester" in an empty folder. The VM has no
# network. A new recipe needs a function here (a test says so).

c_git() {
    sh_check "git version" "git --version | grep -E 'git version [2-9]\.'"
    t_check "git commit" "git init -q r && cd r && git -c user.name=a -c user.email=a@b commit -q --allow-empty -m x && git log --oneline"
}

c_node() {
    t_check "node and npm" "node --version && npm --version && node -e 'process.exit(require(\"crypto\").randomUUID().length === 36 ? 0 : 1)'"
}

c_python() {
    t_check "python, venv, modules" "python --version && python -m venv v && v/bin/pip --version && python -c 'import ssl, sqlite3, tkinter, lzma'"
    sh_check "system python3 unchanged" "python3 --version | grep 'Python 3.12'"
}

c_open_code() {
    t_check "opencode runs" "opencode --version"
    sh_check "opencode license is its own" "grep -qi opencode /opt/open-code/*/LICENSE"
}

c_xwayland() {
    sh_check "Xwayland runs" "Xwayland -version"
}

c_virtual_testing() {
    t_check "xvfb, openbox, xdotool, scrot, imagemagick" "xvfb-run -a sh -c 'openbox & sleep 2; xdotool getdisplaygeometry && scrot s.png && identify s.png'"
    sh_check "cage and wayland tools present" "command -v cage wtype wlrctl grim"
}

c_podman() {
    t_check "podman rootless runs a container" "grep -q '^tester:' /etc/subuid; tar -C /usr/bin -c busybox | podman import -q - localhost/tiny && podman run --rm --network none localhost/tiny /busybox echo ran | grep -qx ran; podman rmi -f localhost/tiny; podman system reset -f"
}

c_gimp() {
    t_check "gimp batch" "timeout 300 gimp -i -d -f -b '(gimp-quit 0)'"
}

c_krita() {
    t_check "krita starts on an X display" "timeout 120 xvfb-run -a krita --version"
}

c_libre_office() {
    t_check "libreoffice converts to pdf" "echo hello > h.txt && soffice --headless --convert-to pdf h.txt && test -s h.pdf"
    sh_check "libreoffice base installed" "dpkg -s libreoffice-base >/dev/null"
}

c_blender() {
    t_check "blender renders python" "blender --background --factory-startup --python-expr 'import bpy,sys; bpy.ops.mesh.primitive_cube_add(); sys.exit(0 if len(bpy.data.objects)>0 else 1)'"
}

c_ollama() {
    sh_check "ollama service active" "for i in \$(seq 60); do systemctl is-active -q ollama && wget -qO- http://127.0.0.1:11434/api/version && exit 0; sleep 1; done; systemctl status ollama; exit 1"
    sh_check "ollama listens on localhost only" "ss -ltnH | grep 11434 | grep 127.0.0.1"
    sh_check "ollama control panel is in the app finder" "e=/usr/share/applications/ollama-control-panel.desktop; desktop-file-validate \$e && grep -x 'Exec=/opt/ollama-control-panel/OllamaControl' \$e && test -x /opt/ollama-control-panel/OllamaControl && test -s \$(sed -n 's/^Icon=//p' \$e)"
    # The picture is for a person to look at: it ends up with the results.
    t_check "ollama control panel opens its window" "xvfb-run -a -s '-screen 0 1280x800x24' sh -c '/opt/ollama-control-panel/OllamaControl > panel.log 2>&1 & p=\$!; for i in \$(seq 60); do w=\$(xdotool search --name \"Ollama Control Panel\" | head -n 1); [ -n \"\$w\" ] && break; sleep 1; done; sleep 10; scrot panel.png; xprop -id \$w WM_CLASS | grep OllamaControl; r=\$?; kill -0 \$p || r=1; kill \$p; cat panel.log; exit \$r'"
    cp /tmp/w/panel.png $R/ollama-control-panel.png 2>/dev/null || :
}

c_chroma_db() {
    sh_check "chroma service answers" "for i in \$(seq 60); do wget -qO- http://127.0.0.1:8000/api/v2/heartbeat && exit 0; sleep 1; done; systemctl status chroma-db; exit 1"
    sh_check "chroma stores and finds text with the ollama embeddings" "/opt/chroma-db/venv/bin/python -c 'import chromadb; from chromadb.utils.embedding_functions import OllamaEmbeddingFunction as O; c=chromadb.HttpClient(host=\"127.0.0.1\",port=8000); col=c.get_or_create_collection(\"verify\", embedding_function=O(url=\"http://localhost:11434\", model_name=\"nomic-embed-text:latest\")); col.upsert(ids=[\"1\",\"2\"], documents=[\"a cat sleeps\",\"the stock market fell\"]); r=col.query(query_texts=[\"a kitten naps\"], n_results=1); c.delete_collection(\"verify\"); assert r[\"ids\"][0][0]==\"1\", r'"
}

c_a2000() {
    sh_check "nvidia driver installed" "dpkg-query -W -f '\${db:Status-Status} \${Package}\n' 'nvidia-driver-*-open' | grep '^installed ' && command -v nvidia-smi"
    sh_check "nvidia modules are the prebuilt ones for the running kernel, signed by Canonical" "for m in nvidia nvidia-modeset nvidia-drm nvidia-uvm; do f=\$(modinfo -F filename \$m); case \$f in /lib/modules/\$(uname -r)/kernel/*) ;; *) echo \"\$m is \$f\"; exit 1;; esac; modinfo -F vermagic \$m | grep \"^\$(uname -r) \" && modinfo -F signer \$m | grep Canonical || exit 1; done"
    # Without a card the driver refuses to start, which it only gets to say once the kernel has accepted the module.
    sh_check "nvidia module loads, with module signatures enforced" "test \$(cat /sys/module/module/parameters/sig_enforce) = Y; if grep -qi '^0x10de' /sys/bus/pci/devices/*/vendor; then modprobe nvidia; else ! out=\$(modprobe nvidia 2>&1); echo \"\$out\" | grep 'No such device'; dmesg | grep 'No NVIDIA GPU found' >/dev/null; fi"
}

c_dotnet() {
    sh_check "two sdks" "test \$(/usr/local/bin/dotnet --list-sdks | grep -cE '^1[01]\.') -ge 2"
    for tf in net10.0 net11.0; do
        t_check "offline console $tf" "dotnet new console -f $tf -o c >/dev/null && dotnet run --project c | grep Hello"
    done
}

c_xunit() {
    t_check "offline xunit3 test" "dotnet new xunit3 -f net10.0 -o t >/dev/null && cd t && dotnet test"
}

c_avalonia() {
    t_check "offline avalonia app builds" "dotnet new avalonia.app -o a >/dev/null && dotnet build a"
    t_check "offline avalonia mvvm builds" "dotnet new avalonia.mvvm -o m >/dev/null && dotnet build m"
}

c_protobuf() {
    t_check "offline protobuf-net round trip" "dotnet new console -f net10.0 -o p >/dev/null && cd p && dotnet add package protobuf-net >/dev/null && printf 'using ProtoBuf;\nMemoryStream s = new();\nSerializer.Serialize(s, new M { N = 7 });\ns.Position = 0;\nConsole.WriteLine(Serializer.Deserialize<M>(s).N);\n[ProtoContract] class M { [ProtoMember(1)] public int N { get; set; } }\n' > Program.cs && dotnet run | grep -x 7"
}

c_sqlite() {
    t_check "offline sqlite query" "dotnet new console -f net10.0 -o s >/dev/null && cd s && dotnet add package Microsoft.Data.Sqlite >/dev/null && printf 'using Microsoft.Data.Sqlite;\nusing SqliteConnection c = new(\"Data Source=:memory:\");\nc.Open();\nusing SqliteCommand q = c.CreateCommand();\nq.CommandText = \"select 6*7\";\nConsole.WriteLine(q.ExecuteScalar());\n' > Program.cs && dotnet run | grep -x 42"
    t_check "offline dotnet-ef tool" "dotnet tool install dotnet-ef --tool-path ./tools && ./tools/dotnet-ef --version"
    sh_check "sqlitebrowser present" "command -v sqlitebrowser"
}

c_godot() {
    t_check "godot runs headless" "godot --headless --version"
    t_check "offline godot C# project builds" "v=\$(godot --headless --version | cut -d. -f1-3); mkdir g && cd g && printf '<Project Sdk=\"Godot.NET.Sdk/%s\"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>\n' \$v > g.csproj && printf 'using Godot;\npublic partial class N : Node { }\n' > N.cs && dotnet build"
    sh_check "export templates linked" "ls /home/tester/.local/share/godot/export_templates/*/version.txt"
}

c_vs_code() {
    t_check "vs code extensions" "l=\$(code --list-extensions); for e in ms-dotnettools.csharp ms-dotnettools.vscode-dotnet-runtime mhutchie.git-graph saoudrizwan.claude-dev; do echo \"\$l\" | grep -ix \$e; done"
    sh_check "vs code user settings and cline rules" "grep -q telemetry /home/tester/.config/Code/User/settings.json && grep -q ollama /home/tester/.cline/data/globalState.json && test -s /home/tester/Documents/Cline/Rules/offline-dotnet.md && test \"\$(stat -c %U /home/tester/Documents/Cline/Rules/offline-dotnet.md)\" = tester"
    sh_check "git defaults" "git config --system core.editor | grep -x 'code --wait'"
}

c_gemma() {
    sh_check "gemma listed and readable" "for i in \$(seq 60); do ollama list | grep gemma4:26b && break; sleep 1; done; ollama show gemma4:26b | grep -i Q4_K_M"
    sh_check "cline uses gemma" "grep -q gemma4:26b /home/tester/.cline/data/globalState.json"
}

c_auto_remote() {
    sh_check "auto-remote user service active" "for i in \$(seq 90); do systemctl --user -M tester@.host is-active -q auto-remote && ss -ltnH | grep :52679 && exit 0; sleep 2; done; systemctl --user -M tester@.host status auto-remote; exit 1"
    sh_check "auto-remote license is its own" "! grep -qi opencode /opt/auto-remote/LICENSE && grep -qi 'MIT' /opt/auto-remote/LICENSE"
    sh_check "auto-remote config and key" "test \"\$(stat -c %a /home/tester/.config/auto-remote/config.json)\" = 600 && grep -q key /home/tester/.config/auto-remote/config.json"
    sh_check "desktop client entry" "test -x /opt/auto-remote/desktop/Markwardt.AutoRemote.DesktopClient && test -f /usr/share/applications/auto-remote.desktop"
}
