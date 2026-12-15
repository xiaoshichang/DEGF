from __future__ import annotations

import argparse
import json
import os
import subprocess
import sys
import shlex
import signal
import time
import shutil
from pathlib import Path


ENGINE_DIR = Path(__file__).resolve().parents[1]
DEFAULT_EXE_CANDIDATES = (
    ENGINE_DIR / "build" / "engine" / "src" / "Debug" / "DEServer.exe",
    ENGINE_DIR / "build" / "engine" / "src" / "engine" / "Debug" / "DEServer.exe",
)
GM_SERVER_ID = "GM"
WINDOW_LAYOUT_ROWS = 2
WINDOW_LAYOUT_COLUMNS = 3


def make_window_title(server_id: str, prefix: str) -> str:
    return f"{prefix}{server_id}"


def make_windows_server_command(exe_path: Path, config_path: Path, server_id: str, prefix: str) -> str:
    title = make_window_title(server_id, prefix)
    return f'title {title} & "{exe_path}" "{config_path}" "{server_id}"'


def make_windows_terminal_args(
    wt_path: str,
    server_ids: list[str],
    exe_path: Path,
    config_path: Path,
    prefix: str,
) -> list[str]:
    args = [wt_path, "--window", "new"]

    for index, server_id in enumerate(server_ids):
        if index > 0:
            args.append(";")

        title = make_window_title(server_id, prefix)
        args.extend(
            [
                "new-tab",
                "--title",
                title,
                "--startingDirectory",
                str(ENGINE_DIR),
                "cmd.exe",
                "/k",
                make_windows_server_command(exe_path, config_path, server_id, prefix),
            ]
        )

    return args


def resolve_default_exe_path() -> Path:
    for candidate in DEFAULT_EXE_CANDIDATES:
        if candidate.exists():
            return candidate

    return DEFAULT_EXE_CANDIDATES[0]


def make_dashboard_url(gm_config: dict) -> str | None:
    endpoint = gm_config.get("http", {}).get("listenEndpoint", {})
    host = endpoint.get("host")
    port = endpoint.get("port")
    if not host or not port:
        return None

    if host == "0.0.0.0":
        host = "127.0.0.1"
    elif host == "::":
        host = "::1"
    if ":" in host:
        host = f"[{host}]"
    return f"http://{host}:{port}/performance/dashboard"


def load_cluster_config(config_path: Path) -> tuple[list[str], str | None]:
    data = json.loads(config_path.read_text(encoding="utf-8"))
    server_ids: list[str] = [GM_SERVER_ID]
    if not isinstance(data.get("login"), dict):
        raise ValueError("A singleton login configuration is required.")
    server_ids.append("Login")
    server_ids.extend(data.get("gate", {}).keys())
    server_ids.extend(data.get("game", {}).keys())
    return server_ids, make_dashboard_url(data.get("gm", {}))


def arrange_windows_with_powershell(server_ids: list[str], prefix: str) -> None:
    if sys.platform != "win32":
        return

    script = r"""
Add-Type @"
using System;
using System.Collections.Generic;
using System.Text;
using System.Runtime.InteropServices;
public static class Win32WindowTools {
    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")]
    public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
    [DllImport("user32.dll")]
    public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll", SetLastError = true)]
    public static extern int GetWindowTextLength(IntPtr hWnd);
    [DllImport("user32.dll", SetLastError = true)]
    public static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);
    [DllImport("user32.dll")]
    public static extern bool MoveWindow(IntPtr hWnd, int X, int Y, int nWidth, int nHeight, bool bRepaint);
    [DllImport("user32.dll")]
    public static extern int GetSystemMetrics(int nIndex);

    public static string GetTitle(IntPtr hWnd) {
        int length = GetWindowTextLength(hWnd);
        if (length <= 0) {
            return "";
        }

        StringBuilder builder = new StringBuilder(length + 1);
        GetWindowText(hWnd, builder, builder.Capacity);
        return builder.ToString();
    }

    public static IntPtr FindWindowByTitle(string title) {
        IntPtr found = IntPtr.Zero;
        EnumWindows(delegate(IntPtr hWnd, IntPtr lParam) {
            if (!IsWindowVisible(hWnd)) {
                return true;
            }

            string windowTitle = GetTitle(hWnd);
            if (windowTitle.Equals(title, StringComparison.OrdinalIgnoreCase) || windowTitle.Contains(title)) {
                found = hWnd;
                return false;
            }

            return true;
        }, IntPtr.Zero);
        return found;
    }
}
"@
$layout = $env:DEGF_WINDOW_LAYOUT | ConvertFrom-Json
$rows = [int]$env:DEGF_WINDOW_ROWS
$columns = [int]$env:DEGF_WINDOW_COLUMNS
$screenWidth = [Win32WindowTools]::GetSystemMetrics(0)
$screenHeight = [Win32WindowTools]::GetSystemMetrics(1)
$cellWidth = [Math]::Max(320, [Math]::Floor($screenWidth / $columns))
$cellHeight = [Math]::Max(240, [Math]::Floor($screenHeight / $rows))
foreach ($entry in $layout) {
    $hWnd = [IntPtr]::Zero
    for ($attempt = 0; $attempt -lt 80; $attempt++) {
        $hWnd = [Win32WindowTools]::FindWindowByTitle($entry.title)
        if ($hWnd -ne [IntPtr]::Zero) {
            break
        }

        Start-Sleep -Milliseconds 100
    }

    if ($hWnd -eq [IntPtr]::Zero) {
        Write-Warning ("Failed to find window for {0}: {1}" -f $entry.serverId, $entry.title)
        continue
    }

    $row = [Math]::Floor($entry.index / $columns)
    $column = $entry.index % $columns
    [Win32WindowTools]::MoveWindow(
        $hWnd,
        [int]($column * $cellWidth),
        [int]($row * $cellHeight),
        [int]$cellWidth,
        [int]$cellHeight,
        $true
    ) | Out-Null
}
"""
    env = dict(**os.environ)
    env["DEGF_WINDOW_LAYOUT"] = json.dumps(
        [
            {"serverId": server_id, "title": make_window_title(server_id, prefix), "index": index}
            for index, server_id in enumerate(server_ids)
        ]
    )
    env["DEGF_WINDOW_ROWS"] = str(WINDOW_LAYOUT_ROWS)
    env["DEGF_WINDOW_COLUMNS"] = str(WINDOW_LAYOUT_COLUMNS)
    subprocess.Popen(
        ["powershell", "-NoProfile", "-ExecutionPolicy", "Bypass", "-Command", script],
        env=env,
        stdin=subprocess.DEVNULL,
        stdout=subprocess.DEVNULL,
        stderr=subprocess.DEVNULL,
        creationflags=subprocess.CREATE_NO_WINDOW,
    )


def close_cluster_windows(prefix: str) -> None:
    if sys.platform != "win32":
        return

    powershell = r"""
Add-Type @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class Win32WindowTools {
    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")]
    public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
    [DllImport("user32.dll")]
    public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll", SetLastError = true)]
    public static extern int GetWindowTextLength(IntPtr hWnd);
    [DllImport("user32.dll", SetLastError = true)]
    public static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);
    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

    public static string GetTitle(IntPtr hWnd) {
        int length = GetWindowTextLength(hWnd);
        if (length <= 0) {
            return "";
        }

        StringBuilder builder = new StringBuilder(length + 1);
        GetWindowText(hWnd, builder, builder.Capacity);
        return builder.ToString();
    }
}
"@
$prefix = $env:DEGF_WINDOW_TITLE_PREFIX
$script:closed = 0
[Win32WindowTools]::EnumWindows({
    param([IntPtr]$hWnd, [IntPtr]$lParam)
    if (-not [Win32WindowTools]::IsWindowVisible($hWnd)) {
        return $true
    }

    $title = [Win32WindowTools]::GetTitle($hWnd)
    if ($title.Contains($prefix)) {
        [Win32WindowTools]::PostMessage($hWnd, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
        $script:closed += 1
    }

    return $true
}, [IntPtr]::Zero) | Out-Null
Write-Output $script:closed
"""
    completed = subprocess.run(
        ["powershell", "-NoProfile", "-ExecutionPolicy", "Bypass", "-Command", powershell],
        env={**os.environ, "DEGF_WINDOW_TITLE_PREFIX": prefix},
        capture_output=True,
        text=True,
        check=False,
    )
    if completed.returncode != 0:
        combined_output = f"{completed.stdout}\n{completed.stderr}".strip()
        raise RuntimeError(f"Failed to close cluster windows: {combined_output}")

    output = completed.stdout.strip()
    if output:
        print(f"Closed {output} cluster window(s)")



def cluster_pids(config_path: Path, exe_path: Path) -> list[int]:
    """Only control nodes started with this exact executable and config."""
    if sys.platform == "win32":
        script = (
            "$ErrorActionPreference='Stop'; "
            "[Console]::OutputEncoding=[System.Text.Encoding]::UTF8; "
            "Get-CimInstance Win32_Process | Where-Object { $_.Name -eq $env:DEGF_EXE } | "
            "Select-Object ProcessId, ExecutablePath, CommandLine | ConvertTo-Json -Compress"
        )
        data = subprocess.check_output(
            ["powershell.exe", "-NoProfile", "-Command", script],
            env={**os.environ, "DEGF_EXE": exe_path.name},
            encoding="utf-8-sig",
        )
        rows = json.loads(data) if data.strip() else []
        result = []
        for row in ([rows] if isinstance(rows, dict) else rows):
            if not row.get("CommandLine") or Path(row.get("ExecutablePath") or "") != exe_path:
                continue
            args = shlex.split(row["CommandLine"], posix=False)
            if len(args) >= 3 and Path(args[1].strip('"')) == config_path:
                result.append(int(row["ProcessId"]))
        return result

    result = []
    for proc in Path("/proc").glob("[0-9]*"):
        try:
            args = (proc / "cmdline").read_bytes().split(b"\0")
            if len(args) >= 3 and Path(os.fsdecode(args[1])) == config_path and (proc / "exe").resolve() == exe_path:
                result.append(int(proc.name))
        except (FileNotFoundError, PermissionError, ProcessLookupError):
            continue
    return result


def kill_pid(pid: int) -> None:
    if sys.platform == "win32":
        subprocess.run(["taskkill", "/PID", str(pid), "/T", "/F"], check=True)
    else:
        os.kill(pid, signal.SIGKILL)


def start_cluster(config_path: Path, exe_path: Path, prefix: str) -> None:
    if not config_path.exists():
        raise FileNotFoundError(f"Config file not found: {config_path}")
    if not exe_path.exists():
        raise FileNotFoundError(f"DEServer executable not found: {exe_path}")

    server_ids, dashboard_url = load_cluster_config(config_path)

    started_processes: list[subprocess.Popen[str]] = []
    try:
        if sys.platform == "win32":
            wt_path = shutil.which("wt.exe")
            if wt_path:
                process = subprocess.Popen(
                    make_windows_terminal_args(wt_path, server_ids, exe_path, config_path, prefix),
                    cwd=str(ENGINE_DIR),
                )
                started_processes.append(process)
                for server_id in server_ids:
                    print(f"Started {server_id} in tab {make_window_title(server_id, prefix)}")
            else:
                for server_id in server_ids:
                    title = make_window_title(server_id, prefix)
                    # Pass CMD a raw command line; argument lists escape quotes with backslashes that CMD treats literally.
                    command = make_windows_server_command(exe_path, config_path, server_id, prefix)
                    process = subprocess.Popen(
                        f'cmd.exe /d /s /k "{command}"',
                        cwd=str(ENGINE_DIR),
                        creationflags=subprocess.CREATE_NEW_CONSOLE,
                    )
                    started_processes.append(process)
                    print(f"Started {server_id} in window {title}")
                    time.sleep(0.2)

                arrange_windows_with_powershell(server_ids, prefix)
        else:
            for server_id in server_ids:
                process = subprocess.Popen(
                    [str(exe_path), str(config_path), server_id],
                    cwd=str(ENGINE_DIR),
                    stdin=subprocess.DEVNULL,
                    stdout=subprocess.DEVNULL,
                    stderr=subprocess.DEVNULL,
                )
                started_processes.append(process)
                print(f"Started {server_id}")
                time.sleep(0.2)
    except Exception:
        for process in started_processes:
            if process.poll() is None:
                kill_pid(process.pid)
        raise

    if dashboard_url:
        print(f"Performance Dashboard: {dashboard_url}")


def main(demo: Path, *, stop: bool) -> int:
    action = "stop" if stop else "start"
    parser = argparse.ArgumentParser(description=f"{action.capitalize()} the {demo.name} server cluster.")
    default_config = demo / "Config" / "local-dev.json"
    parser.add_argument("--config", type=Path, default=default_config)
    parser.add_argument("--exe", type=Path, default=resolve_default_exe_path())
    args = parser.parse_args()
    config = args.config.resolve()
    exe = args.exe.resolve()
    prefix = f"DEGF-{demo.name}-"
    try:
        pids = cluster_pids(config, exe)
        if stop:
            for pid in pids:
                kill_pid(pid)
            if config == default_config:
                close_cluster_windows(prefix)
            print(f"Stopped {len(pids)} nodes for {config}")
        elif pids:
            raise RuntimeError(f"Cluster already running for {config}, PIDs: {pids}")
        else:
            start_cluster(config, exe, prefix)
        return 0
    except Exception as exc:
        print(f"Failed to {action} cluster: {exc}", file=sys.stderr)
        return 1
