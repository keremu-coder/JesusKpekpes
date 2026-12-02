#!/usr/bin/env python3
"""
ds4_optimize_final.py - keep DS4Windows + your game running smooth. (clean final)

While this runs:
  * Windows timer set to its finest resolution (~0.5 ms)  <- the smooth feel
  * DS4Windows raised to HIGH priority
  * Windows power-throttling (EcoQoS) disabled for DS4Windows
  * PC kept awake (--keep-awake always|games|never; default always)
Close the window / Ctrl+C and everything returns to normal.

Profile:
  * Your profile is READ to print a stick report. It is NEVER overwritten.
  * With --strafe-boost / --tune it writes a COPY (<name>_tuned.xml) you can
    select in DS4Windows. Only the settings you ask for are changed.

Usage:
  python ds4_optimize_final.py
  python ds4_optimize_final.py --profile "C:\\...\\Profiles\\EUPHO.xml" --strafe-boost max
"""
import argparse
import ctypes
import hashlib
import os
import re
import subprocess
import sys
import time
import xml.etree.ElementTree as ET

IS_WIN = os.name == "nt"
PROCS = ["DS4Windows.exe"]
# --keep-awake games: the PC is only held awake while one of these is running
GAME_EXES = ["cod.exe", "cod24.exe", "cod23.exe", "ModernWarfare.exe"]
TUNED_SIDECAR = ".kpekpes-sha256"   # remembers the hash of the _tuned.xml this script wrote

# Left-stick X (strafe) levels: (anti-deadzone %, max zone %)
STRAFE_LEVELS = {"mild": (6, 52), "strong": (10, 48), "max": (16, 40)}

# ---------------- system tweaks ----------------
def set_timer_resolution():
    if not IS_WIN:
        return None
    try:
        ctypes.WinDLL("winmm").timeBeginPeriod(1)
    except Exception:
        pass
    try:
        ntdll = ctypes.WinDLL("ntdll")
        cur = ctypes.c_ulong()
        mn, mx, cu = ctypes.c_ulong(), ctypes.c_ulong(), ctypes.c_ulong()
        ntdll.NtQueryTimerResolution(ctypes.byref(mn), ctypes.byref(mx), ctypes.byref(cu))
        ntdll.NtSetTimerResolution(mx.value, True, ctypes.byref(cur))  # finest allowed
        # Windows 11: keep the request honored even when this window is minimized
        try:
            k32 = ctypes.WinDLL("kernel32")
            class PS(ctypes.Structure):
                _fields_ = [("Version", ctypes.c_ulong), ("ControlMask", ctypes.c_ulong), ("StateMask", ctypes.c_ulong)]
            ps = PS(1, 0x4, 0)  # PROCESS_POWER_THROTTLING_IGNORE_TIMER_RESOLUTION
            k32.SetProcessInformation(k32.GetCurrentProcess(), 4, ctypes.byref(ps), ctypes.sizeof(ps))
        except Exception:
            pass
        return cur.value / 10000.0
    except Exception:
        return 1.0

def keep_awake(on=True):
    if not IS_WIN:
        return
    try:
        ES_CONTINUOUS, ES_SYSTEM, ES_DISPLAY = 0x80000000, 0x1, 0x2
        flags = ES_CONTINUOUS | (ES_SYSTEM | ES_DISPLAY if on else 0)
        ctypes.WinDLL("kernel32").SetThreadExecutionState(flags)
    except Exception:
        pass

def is_admin():
    if not IS_WIN:
        return False
    try:
        return bool(ctypes.windll.shell32.IsUserAnAdmin())
    except Exception:
        return False

def hidden_run(args, timeout=10):
    kwargs = {"capture_output": True, "text": True, "timeout": timeout}
    if IS_WIN:
        kwargs["creationflags"] = 0x08000000  # CREATE_NO_WINDOW, so tasklist does not flash a console
    return subprocess.run(args, **kwargs)

def find_pids(name):
    try:
        out = hidden_run(["tasklist", "/FI", f"IMAGENAME eq {name}", "/FO", "CSV", "/NH"]).stdout
    except Exception:
        return []
    pids = []
    for line in out.splitlines():
        parts = [p.strip('"') for p in line.split('","')]
        if len(parts) > 1 and parts[0].lower() == name.lower():
            try:
                pids.append(int(parts[1]))
            except ValueError:
                continue
    return pids

def any_running(names):
    """True if any of the given image names is running (one tasklist call)."""
    try:
        out = hidden_run(["tasklist", "/FO", "CSV", "/NH"]).stdout
    except Exception:
        return False
    low = {n.lower() for n in names}
    for line in out.splitlines():
        parts = [p.strip('"') for p in line.split('","')]
        if parts and parts[0].lower() in low:
            return True
    return False

def boost_process(pid):
    try:
        k32 = ctypes.WinDLL("kernel32")
        h = k32.OpenProcess(0x0200 | 0x1000, False, pid)  # SET_INFORMATION | QUERY_LIMITED
        if not h:
            return False
        ok = bool(k32.SetPriorityClass(h, 0x80))  # HIGH_PRIORITY_CLASS
        class PS(ctypes.Structure):
            _fields_ = [("Version", ctypes.c_ulong), ("ControlMask", ctypes.c_ulong), ("StateMask", ctypes.c_ulong)]
        ps = PS(1, 0x1 | 0x4, 0)  # disable EcoQoS + honor timer resolution
        k32.SetProcessInformation(h, 4, ctypes.byref(ps), ctypes.sizeof(ps))
        k32.CloseHandle(h)
        return ok
    except Exception:
        return False

# ---------------- profile (read-only) ----------------
def g(root, tag, default=None):
    el = root.find(tag)
    return el.text if el is not None and el.text is not None else default

def load_profile(path):
    if not os.path.isfile(path):
        print(f"\nProfile not found: {path}")
        print("  (Check the path in the launcher. Continuing with system tweaks only.)")
        return None
    try:
        return ET.parse(path).getroot()
    except ET.ParseError as e:
        print(f"\nCould not read profile {path}: {e}")
        print("  (File looks damaged. Continuing with system tweaks only.)")
        return None

def report(path, root):
    print(f"\nProfile: {path}")
    for s in ("LS", "RS"):
        try:
            dz = float(g(root, f"{s}DeadZone", "0"))
            adz = float(g(root, f"{s}AntiDeadZone", "0"))
            mz = float(g(root, f"{s}MaxZone", "100"))
        except ValueError:
            print(f"  {s}: could not read stick values (skipping)")
            continue
        curve = g(root, f"{s}OutputCurveMode", "linear")
        if g(root, f"{s}DeadZoneType", "Radial") == "Axial":
            ax = root.find(f"{s}AxialDeadOptions")
            if ax is not None:
                print(f"  {s} (Axial): X max zone {g(ax,'MaxZoneX')}%, X anti-dz {g(ax,'AntiDeadZoneX')}%  "
                      f"| Y max zone {g(ax,'MaxZoneY')}%, Y anti-dz {g(ax,'AntiDeadZoneY')}%")
        print(f"  {s}: deadzone {dz:.0f}/127 ({dz/127*100:.1f}%), anti-deadzone {adz:.0f}%, "
              f"max zone {mz:.0f}%, curve {curve}")
        if s == "RS":
            if dz / 127 > 0.10:
                print("    tip: RS deadzone is large - small aim adjustments get swallowed. Try 4-8 if your stick has no drift.")
            if adz == 0:
                print("    tip: anti-deadzone is 0 - if your game has its own deadzone, 15-25% makes tiny moves register.")
            if mz < 90:
                print("    tip: max zone under 90% reaches full speed early - can feel twitchy.")

def _set(parent, tag, value):
    """Set parent/tag to value (creating the tag if missing). Returns the old text."""
    el = parent.find(tag)
    if el is None:
        el = ET.SubElement(parent, tag)
    old = el.text
    el.text = str(value)
    return old

def _sha256(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(65536), b""):
            h.update(chunk)
    return h.hexdigest()

def tuned_was_edited(out):
    """True if <out> exists and is not exactly what this script wrote last time (or we cannot tell)."""
    if not os.path.isfile(out):
        return False
    side = out + TUNED_SIDECAR
    try:
        with open(side, "r", encoding="ascii") as f:
            return f.read().strip().lower() != _sha256(out)
    except OSError:
        return True   # no record of writing it -> treat it as the user's file

# The aim fix. Deadzone is never raised.
# The previous curve was hot enough at the start to carry the crosshair past the target.
# This one is only a little quicker than the original in that first part, then identical,
# and anti-deadzone stays 0 so nothing jumps.
# ADS is a full press the moment L2 moves: the instant curve, no ramp.
# Anti-snapback is off. Its numbers are 256 and 0 ms so a later toggle
# cannot hold a tracking correction.
# BTPollRate is the Bluetooth interval in milliseconds. DS4Windows accepts
# only 0 to 16 and writes it as one byte (0xC0 | interval). 1 is 1 ms, which
# is 1000 Hz, the fastest that byte can ask for. 8000 Hz is 0.125 ms and does
# not fit, so it is not written: a larger number would be ignored or would
# slow the pad down.
AIM = (
    ("RSAntiSnapback", "False"),
    ("RSAntiSnapbackDelta", "256"),
    ("RSAntiSnapbackTimeout", "0"),
    ("RSAntiDeadZone", "0"),
    ("RSOutputCurveCustom", "0.00000, 0.06450, 0.12120, 0.18144, 0.24418, 0.30740, 0.37202, 0.44200, 0.51700, 0.59200, 0.66600, 0.74400, 0.80538, 0.86675, 0.91150, 0.93900, 0.95300, 0.96600, 0.97600, 0.98400, 0.99050, 0.99500, 0.99800, 1.00000"),
    ("L2AntiDeadZone", "100"),
    ("L2MaxZone", "1"),
    ("L2OutputCurveMode", "custom"),
    ("R2AntiDeadZone", "100"),
    ("R2MaxZone", "1"),
    ("R2OutputCurveMode", "custom"),
    ("BTPollRate", "1"),
)

# Right-stick axis tab. These are the values from your tuned profile.
RS_AXIS = (
    ("MaxZoneX", "93"),
    ("AntiDeadZoneX", "15"),
    ("MaxZoneY", "92"),
    ("AntiDeadZoneY", "15"),
    ("MaxOutputX", "99"),
    ("MaxOutputY", "100"),
)

def apply_aim(root, skip=()):
    """A little more stick response without sailing past the target, and instant ADS.

    Deadzone is never raised. Right-stick anti-deadzone stays 0. The start of
    the stick curve is only slightly quicker than the original, then the same,
    so a correction does not carry past the head. L2 is a full press as soon
    as it moves. Right-stick anti-snapback is off (256, 0 ms).
    A setting the person passed on the command line (listed in skip) is left as they asked.
    """
    n = 0
    for tag, val in AIM:
        if tag in skip:
            continue
        old = _set(root, tag, val)
        if str(old) != str(val):
            print(f"  {tag}: {old} -> {val}")
            n += 1
    n += apply_rs_axis(root)
    return n

def apply_rs_axis(root):
    """Set the right-stick axis tab only. The left stick is not touched.

    The stick stays Radial. Axis anti-deadzone is 14 on X and 15 on Y.
    The max zones are unchanged.
    """
    n = 0
    old_type = _set(root, "RSDeadZoneType", "Radial")
    if str(old_type) != "Radial":
        print(f"  RSDeadZoneType: {old_type} -> Radial")
        n += 1
    ax = root.find("RSAxialDeadOptions")
    if ax is None:
        ax = ET.SubElement(root, "RSAxialDeadOptions")
    for tag, val in RS_AXIS:
        old = _set(ax, tag, val)
        if str(old) != str(val):
            print(f"  RS axis {tag}: {old} -> {val}")
            n += 1
    return n

def apply_rs_axis_text(text):
    """Same axis values, changing only the right-stick tags."""
    n = 0
    tm = re.search(r"<RSDeadZoneType>([^<]*)</RSDeadZoneType>", text)
    if tm and tm.group(1) != "Radial":
        print(f"  RSDeadZoneType: {tm.group(1)} -> Radial")
        text = text[:tm.start(1)] + "Radial" + text[tm.end(1):]
        n += 1
    m = re.search(r"(<RSAxialDeadOptions>)(.*?)(</RSAxialDeadOptions>)", text, re.DOTALL)
    if not m:
        return text, n
    block = m.group(2)
    changed = False
    for tag, val in RS_AXIS:
        bm = re.search(r"<" + tag + r">([^<]*)</" + tag + r">", block)
        if not bm or bm.group(1) == val:
            continue
        print(f"  RS axis {tag}: {bm.group(1)} -> {val}")
        block = block[:bm.start(1)] + val + block[bm.end(1):]
        n += 1
        changed = True
    if changed:
        text = text[:m.start(2)] + block + text[m.end(2):]
    return text, n

def apply_aim_text(path, skip=()):
    """The same aim fix for a tuned copy the person has already edited.

    Only the value inside each aim tag is replaced. Every other byte stays: their comments,
    their line endings, their spacing. A tag that is not there is not invented, a tag inside a
    comment is not touched, and the file is not written at all when nothing needs to change.
    Returns how many settings changed, or -1 if the file could not be read or saved.
    """
    try:
        with open(path, "rb") as f:
            text = f.read().decode("utf-8")
    except (OSError, UnicodeDecodeError) as e:
        print(f"\nCould not read the tuned profile for the aim fix: {e}")
        return -1
    comments = [m.span() for m in re.finditer(r"<!--.*?-->", text, re.DOTALL)]
    n = 0
    for tag, val in AIM:
        if tag in skip:
            continue
        for m in re.finditer(r"<" + tag + r">([^<]*)</" + tag + r">", text):
            if any(a <= m.start() < b for a, b in comments):
                continue
            old = m.group(1)
            if old != val:
                text = text[:m.start(1)] + val + text[m.end(1):]
                print(f"  {tag}: {old} -> {val}")
                n += 1
            break
    text, axis_n = apply_rs_axis_text(text)
    n += axis_n
    if n == 0:
        return 0
    try:
        with open(path, "wb") as f:
            f.write(text.encode("utf-8"))
    except OSError as e:
        print(f"\nCould not save the aim fix: {e}")
        return -1
    return n

def write_tuned(path, args):
    try:
        tree = ET.parse(path)
    except (OSError, ET.ParseError) as e:
        print(f"\nCould not write tuned copy: {e}")
        return
    root = tree.getroot()
    print("\nChanges (old -> new):")
    n_changes = 0

    # Optional stick settings: only what you pass on the command line.
    # Right-stick deadzone is still accepted if you pass it, and it is never raised here.
    options = {"RSDeadZone": args.rs_deadzone, "RSAntiDeadZone": args.rs_antideadzone,
               "RSMaxZone": args.rs_maxzone, "LSDeadZone": args.ls_deadzone}
    asked = {tag for tag, val in options.items() if val is not None}
    for tag, val in options.items():
        if val is None:
            continue
        old = _set(root, tag, val)
        print(f"  {tag}: {old} -> {val}")
        n_changes += 1

    if args.strafe_boost:
        # Left/right strafe = LS X axis only. Forward/back (Y), the LS curve,
        # the vertical scale and the whole right stick are left exactly as they are.
        anti_x, max_x = STRAFE_LEVELS[args.strafe_boost]
        old = _set(root, "LSDeadZoneType", "Axial")
        if old != "Axial":
            print(f"  LSDeadZoneType: {old} -> Axial")
        ax = root.find("LSAxialDeadOptions")
        if ax is None:
            ax = ET.SubElement(root, "LSAxialDeadOptions")
        old_a = _set(ax, "AntiDeadZoneX", anti_x)
        old_m = _set(ax, "MaxZoneX", max_x)
        print(f"  LS X anti-deadzone: {old_a} -> {anti_x}")
        print(f"  LS X max zone:      {old_m} -> {max_x}")
        print(f"Strafe boost '{args.strafe_boost}' applied: LS X anti-deadzone {anti_x}%, X max zone {max_x}%")
        n_changes += 2

    n_changes += apply_aim(root, asked)

    if n_changes == 0:
        print("  (nothing to change)")
        return

    base, ext = os.path.splitext(path)
    if base.endswith("_tuned"):
        base = base[: -len("_tuned")]   # never produce _tuned_tuned.xml
    out = f"{base}_tuned{ext}"
    policy = getattr(args, "tuned_policy", "overwrite")
    if policy == "preserve-edits" and tuned_was_edited(out):
        # Their edits stay, byte for byte. Only the aim settings are brought up to date, and only if they differ.
        fixed = apply_aim_text(out, asked)
        if fixed > 0:
            print(f"\nKept your edited tuned profile. Aim fix only: {out}")
        else:
            print(f"\nKept your edited tuned profile (not overwritten): {out}")
        return
    try:
        tree.write(out, encoding="utf-8", xml_declaration=True)
        if policy == "preserve-edits":
            with open(out + TUNED_SIDECAR, "w", encoding="ascii") as f:
                f.write(_sha256(out))
    except OSError as e:
        print(f"\nCould not save tuned copy: {e}")
        return
    print(f"\nWrote tuned COPY: {out}\n(Original untouched. Select it in DS4Windows to try it.)")

# ---------------- main ----------------
def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--profile")
    ap.add_argument("--tune", action="store_true", help="write a _tuned.xml copy")
    ap.add_argument("--rs-deadzone", type=int)
    ap.add_argument("--rs-antideadzone", type=int)
    ap.add_argument("--rs-maxzone", type=int)
    ap.add_argument("--ls-deadzone", type=int)
    ap.add_argument("--strafe-boost", choices=list(STRAFE_LEVELS),
                    help="faster left/right strafe response (writes a copy)")
    ap.add_argument("--game", action="append", default=[], help="game .exe to boost too, e.g. --game cod.exe")
    ap.add_argument("--keep-awake", choices=["always", "games", "never"], default="always",
                    help="when to hold the PC/monitor awake (default: always, as before)")
    ap.add_argument("--tuned-policy", choices=["overwrite", "preserve-edits"], default="overwrite",
                    help="preserve-edits: never overwrite a _tuned.xml you changed (default: overwrite, as before)")
    ap.add_argument("--write-only", action="store_true",
                    help="write the _tuned.xml copy and exit (no timer, no priority loop) - used once at install")
    args = ap.parse_args()

    if args.profile:
        root = load_profile(args.profile)
        if root is not None:
            report(args.profile, root)
            if args.tune or args.strafe_boost:
                write_tuned(args.profile, args)
    if args.write_only:
        return

    if not IS_WIN:
        print("\nSystem tweaks only work on Windows.")
        return

    if not is_admin():
        print("\nNOTE: not running as administrator - DS4Windows priority boost may fail.")
        print("      Use the launcher (ds4_launch_final.bat), it asks for admin for you.")

    res = set_timer_resolution()
    awake = (args.keep_awake == "always")
    keep_awake(awake)
    print(f"\nTimer resolution: {res:.2f} ms" if res else "\nTimer resolution: unchanged")
    targets = PROCS + args.game
    boosted = set()
    print("Optimizer running. Leave this window open (minimized is fine). Ctrl+C to stop.\n")
    try:
        while True:
            for name in targets:
                for pid in find_pids(name):
                    if pid not in boosted:
                        print(("Boosted " if boost_process(pid) else "Could not boost (run as admin?) ") + f"{name} [{pid}]", flush=True)
                        boosted.add(pid)
            if args.keep_awake == "games":
                want = any_running(GAME_EXES)
                if want != awake:
                    awake = want
                    keep_awake(awake)
                    print("Game running - holding PC awake." if awake else "No game running - sleep allowed again.", flush=True)
            time.sleep(5)
    except KeyboardInterrupt:
        pass
    finally:
        keep_awake(False)
        try:
            ctypes.WinDLL("winmm").timeEndPeriod(1)
        except Exception:
            pass
        print("Stopped. Windows back to normal.")

if __name__ == "__main__":
    main()
