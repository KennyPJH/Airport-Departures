from pathlib import Path
from zipfile import ZipFile, ZIP_DEFLATED
import csv
import hashlib
import io
import sys
import xml.etree.ElementTree as ET

version = sys.argv[1]
root = Path(__file__).resolve().parents[2]
runtime = root / "outputs" / "airport-departures"
output = runtime.parent / f"Airport-Departures-Windows-{version}.zip"
verified = runtime / "validation"
for name in ("result.txt", "saver-result.txt"):
    assert (verified / name).read_text(encoding="utf-8-sig").startswith("PASS:"), name

files = {name: root / name for name in (
    "run.cmd", "install-saver.cmd", "uninstall-saver.cmd", "preview-saver.cmd", "THIRD-PARTY-NOTICES.txt",
)}
for source in (root / "licenses").glob("*.txt"):
    files[source.relative_to(root).as_posix()] = source
configs = ("Airport-Departures.exe.config", "Airport-Departures.scr.config")
for name in ("Airport-Departures.exe", "Airport-Departures.scr", "modules.tsv") + configs:
    files["bin/" + name] = runtime / name
for folder in ("modules", "resources", "assets"):
    for source in (runtime / folder).rglob("*"):
        if source.is_file() and source.name != "Airport-Checks.tsv":
            files["bin/" + source.relative_to(runtime).as_posix()] = source

readme = f"""Airport-Departures {version}
Windows 10/11 · .NET Framework 4.8

解压整个 ZIP，保留整个 bin 目录及其中的 .config 文件。
双击 run.cmd 启动。先选机场，再按需选择航站楼或 UI 版式。
右键菜单的「自动播放」可按版式设置翻页和语言切换间隔。
实时航班查询需要联网。

双击 preview-saver.cmd 试运行屏保。
把解压后的目录放在固定位置，再双击 install-saver.cmd 安装屏保。
在 Windows 屏保设置中设置等待时间。点击「设置」可为每块显示器选择轮播或独立航显。
卸载屏保时，先关闭 Windows 屏保设置，再双击 uninstall-saver.cmd。桌面程序和逐屏配置保留。

源码和使用说明
https://github.com/KennyPJH/Airport-Departures

第三方资源说明见 THIRD-PARTY-NOTICES.txt 和 licenses 目录。
"""
with ZipFile(output, "w", ZIP_DEFLATED, compresslevel=6) as archive:
    for name, source in sorted(files.items()):
        archive.write(source, name)
    archive.writestr("README.txt", readme.encode("utf-8-sig"))

with ZipFile(output) as archive:
    assert archive.testzip() is None, "ZIP integrity check"
    assert set(archive.namelist()) == set(files) | {"README.txt"}
    for name, source in files.items():
        assert hashlib.sha256(archive.read(name)).digest() == hashlib.sha256(source.read_bytes()).digest(), name
    for name in configs:
        configuration = ET.fromstring(archive.read("bin/" + name))
        probing = configuration.find("./runtime/{urn:schemas-microsoft-com:asm.v1}assemblyBinding/{urn:schemas-microsoft-com:asm.v1}probing")
        assert probing is not None and probing.get("privatePath") == "modules", name
    manifest = io.StringIO(archive.read("bin/modules.tsv").decode("utf-8-sig"))
    modules = list(csv.DictReader(manifest, delimiter="\t"))
    assert len(modules) == 11
    for module in modules:
        assert hashlib.sha256(archive.read("bin/" + module["File"])).hexdigest().upper() == module["SHA256"], module["Module"]
    assert not any("haneda.cmd" in name.lower() or "validation/" in name.lower() or "airport-checks" in name.lower()
                   for name in archive.namelist())
print(f"Verified {len(files) + 1} files and {len(modules)} module hashes in {output}")
