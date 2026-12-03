# What the test VM runs, as root, from a unit that Verify.cs puts on its disk. config.sh (written by Verify.cs) says what to test:
# ALL (bundle ids), ALONE ("name|ids to install|ids to remove|bundles folder"), PROBE (the smallest bundle, used for the checks of the
# app itself), NEEDED (an id another selected bundle requires, or empty), AGAIN (ids to reinstall), REBOOT (names to check again after
# the reboot). Every result is a line in results/summary.txt starting with PASS, FAIL or LEFT; "== DONE" ends a complete run.

export HOME=/root
APP=/srv/bundler/Bundler
R=/mnt/results
STATE=/root/.config/BlueHeighliner.Bundler/state
B="--bundles /mnt/bundles"
. /mnt/v/config.sh

say() { echo "$*" >> $R/summary.txt; }

check() {
    local name=$1
    shift
    if timeout 900 "$@" > $R/check.log 2>&1; then
        say "PASS $name"
    else
        say "FAIL $name (exit $?): $(tail -n 6 $R/check.log | tr '\n' ' ' | cut -c1-700)"
        cp $R/check.log "$R/fail-$(echo "$name" | tr -c 'a-zA-Z0-9' '_').log"
    fi
}

sh_check() { local name=$1; check "$name" bash -ec "set -o pipefail; $2"; }

t_check() { check "$1" runuser -l tester -c "set -e; export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1; rm -rf /tmp/w; mkdir -p /tmp/w; cd /tmp/w; $2"; }

bundler() {
    local log=$1
    shift
    if timeout 3600 $APP "$@" < /dev/null > "$R/$log.log" 2>&1; then
        say "PASS $log"
    else
        say "FAIL $log (exit $?): $(grep -E 'ERROR|rror' "$R/$log.log" | tail -n 5 | tr '\n' ' ' | cut -c1-900)"
    fi
}

# The command has to fail and say why.
refused() {
    local name=$1 expected=$2 code=0
    shift 2
    $APP "$@" < /dev/null > $R/refused.log 2>&1 || code=$?
    if [ $code -ne 0 ] && grep -qE "$expected" $R/refused.log; then
        say "PASS $name"
    else
        say "FAIL $name (exit $code): $(tail -n 3 $R/refused.log | tr '\n' ' ' | cut -c1-700)"
    fi
}

checks() { "c_$(echo "$1" | tr - _)"; }

snapshot() {
    dpkg-query -W -f '${db:Status-Status} ${Package} ${Version}\n' | grep '^installed ' | awk '{print $2, $3}' | sort > $R/$1.pkgs
    find /opt /usr/local /etc/systemd/system /usr/share/applications /etc/apt /var/lib/systemd/linger \( -type f -o -type l \) 2>/dev/null | sort > $R/$1.files
    getent passwd | cut -d: -f1 | sort > $R/$1.users
    getent group | cut -d: -f1 | sort > $R/$1.groups
    cat /etc/environment /etc/subuid /etc/subgid > $R/$1.etc 2>/dev/null
    git config --system --list > $R/$1.git 2>/dev/null || :
}

# An uninstall keeps ChromaDB's data and with it its account, on purpose: check that, then remove both so the comparison is clean.
forget_chroma_data() {
    if [ -d /var/lib/chroma-db ] && [ ! -d /opt/chroma-db ]; then
        sh_check "chroma data and its account are kept by the uninstall" "getent passwd chroma && test -n \"\$(ls -A /var/lib/chroma-db)\""
        rm -rf /var/lib/chroma-db
        userdel chroma 2>/dev/null
        groupdel chroma 2>/dev/null
    fi
}

# Upgraded system packages stay upgraded after an uninstall (by design); packages may be neither added nor missing.
same_as_base() {
    forget_chroma_data
    snapshot after
    local out="" added removed upgraded part
    added=$(comm -13 <(awk '{print $1}' $R/base.pkgs) <(awk '{print $1}' $R/after.pkgs) | tr '\n' ' ')
    removed=$(comm -23 <(awk '{print $1}' $R/base.pkgs) <(awk '{print $1}' $R/after.pkgs) | tr '\n' ' ')
    upgraded=$(join $R/base.pkgs $R/after.pkgs | awk '$2 != $3' | wc -l)
    [ -z "$added" ] || out="$out [packages added: $(echo $added | cut -c1-600)]"
    [ -z "$removed" ] || out="$out [packages removed: $(echo $removed | cut -c1-600)]"
    for part in files users groups etc git; do
        cmp -s $R/base.$part $R/after.$part || out="$out [$part: $(diff $R/base.$part $R/after.$part | grep '^[<>]' | head -n 8 | tr '\n' ' ' | cut -c1-500)]"
    done
    local records=$(ls $STATE 2>/dev/null | tr '\n' ' ')
    [ -z "$records" ] || out="$out [records remain: $records]"
    if [ -z "$out" ]; then say "PASS $1: nothing left behind ($upgraded system packages stay upgraded)"; else say "LEFT $1:$out"; fi
}

. /mnt/v/checks.sh

phase=$(cat /var/lib/verify-phase 2>/dev/null || echo 1)
mkdir -p /mnt/bundles /mnt/split /mnt/app /srv/bundler
for share in bundles split app; do
    mount -t 9p -o trans=virtio,version=9p2000.L,msize=1048576,ro $share /mnt/$share || say "FAIL mount $share"
done
cp -a /mnt/app/. /srv/bundler/
say "== boot phase $phase kernel $(uname -r) interfaces: $(ls /sys/class/net | tr '\n' ' ')"
sleep 30

if [ "$phase" = 1 ]; then
    snapshot base

    say "== signatures"
    refused "before the key is trusted, -y alone does not install" "does not trust" install -y $PROBE $B
    bundler key-trust key trust -y /mnt/v/signing-key.pub.pem
    sh_check "the trusted key is listed by its name" "$APP key < /dev/null | grep -E '^  [^ ].* [0-9a-f]{64}' | grep -v 'unnamed key'"
    for mode in forged swapped added unsigned old; do
        python3 -I /mnt/v/tamper.py $mode /mnt/bundles/$PROBE.bundle /tmp/$mode/$PROBE.bundle || say "FAIL could not make the $mode bundle"
    done
    refused "a bundle whose script and checksums were replaced is not installed by -y alone" "does not match its content" install -y $PROBE --bundles /tmp/forged
    refused "an unsigned bundle is not installed by -y alone" "not signed" install -y $PROBE --bundles /tmp/unsigned
    refused "a bundle with a changed file is refused even when unverified ones are allowed" "do not match its checksums" install -y --allow-unverified $PROBE --bundles /tmp/swapped
    refused "a bundle with an added file is refused even when unverified ones are allowed" "do not match its checksums" install -y --allow-unverified $PROBE --bundles /tmp/added
    sh_check "list marks an unsigned bundle" "$APP list --bundles /tmp/unsigned < /dev/null > /tmp/u.log; grep UNVERIFIED /tmp/u.log"
    sh_check "the warning about an unsigned bundle can be declined" "! printf 'y\nn\n' | $APP install $PROBE --bundles /tmp/unsigned > /tmp/q.log 2>&1; grep 'Install anyway' /tmp/q.log && grep cancelled /tmp/q.log"
    bundler unverified-install install -y --allow-unverified $PROBE --bundles /tmp/unsigned
    sh_check "installing an unsigned bundle logged the warning" "grep 'WARNING: $PROBE has no verified signature: it is not signed' $R/unverified-install.log"
    bundler unverified-uninstall uninstall -y $PROBE $B
    sh_check "list names a file made by an older build" "$APP list --bundles /tmp/old < /dev/null > /tmp/o.log; grep -i 'made by an older Bundler build' /tmp/o.log"
    rm -rf /tmp/forged /tmp/swapped /tmp/added /tmp/unsigned /tmp/old
    same_as_base "signature checks"

    say "== each bundle alone"
    for entry in "${ALONE[@]}"; do
        IFS='|' read -r name install remove from <<< "$entry"
        bundler "alone-install-$name" install -y $install --bundles $from
        checks $name
        if [ "$name" = vs-code ]; then
            echo "my own rule" >> /home/tester/Documents/Cline/Rules/offline-dotnet.md
        fi
        bundler "alone-uninstall-$name" uninstall -y $remove --bundles $from
        if [ "$name" = vs-code ]; then
            sh_check "vs-code uninstall keeps a rules file the user edited" "grep 'my own rule' /home/tester/Documents/Cline/Rules/offline-dotnet.md"
            rm -f /home/tester/Documents/Cline/Rules/offline-dotnet.md
        fi
        same_as_base "$name alone"
    done

    say "== records of older builds"
    mkdir -p $STATE/oldwithscript $STATE/oldwithout
    printf 'installed=2026-01-01T00:00:00+00:00\nusers=tester\n' | tee $STATE/oldwithscript/installed $STATE/oldwithout/installed >/dev/null
    printf '#!/bin/bash\ntouch /tmp/legacy-ran\n' > $STATE/oldwithscript/uninstall.sh
    sh_check "installs of older builds are listed" "$APP list $B < /dev/null > /tmp/list.log; grep oldwithscript /tmp/list.log && grep oldwithout /tmp/list.log"
    bundler legacy-uninstall uninstall -y oldwithscript $B
    sh_check "its recorded uninstall script ran" "test -f /tmp/legacy-ran && test ! -e $STATE/oldwithscript"
    refused "an install without a recorded script is refused with the reason" "recorded no uninstall script" uninstall -y oldwithout $B
    rm -rf $STATE/oldwithout /tmp/legacy-ran

    say "== all together"
    bundler all-install install -y $ALL $B
    bundler all-list list $B
    for name in $NAMES; do checks $name; done
    bundler all-install-again install -y $PROBE $B
    sh_check "installing an installed bundle is skipped" "grep 'already installed, skipped' $R/all-install-again.log"
    [ -z "$NEEDED" ] || refused "uninstall refuses a bundle another needs" "needs? " uninstall -y $NEEDED $B
    bundler all-reinstall reinstall -y $AGAIN $B
    echo 2 > /var/lib/verify-phase
    say "== rebooting"
    sync
    systemctl reboot
    exit 0
fi

say "== after reboot"
for name in $REBOOT; do checks $name; done
bundler final-uninstall uninstall -y $ALL $B
same_as_base "everything"
case " $NAMES " in
    *" auto-remote "*) sh_check "user data is kept" "test -f /home/tester/.config/auto-remote/config.json" ;;
esac
say "== DONE"
sync
systemctl poweroff
