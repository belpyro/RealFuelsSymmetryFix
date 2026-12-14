#!/usr/bin/env python3
"""Build, regression-test, package, and optionally install the RealFuels UI fix."""
import argparse
import ast
import builtins
import hashlib
import json
import keyword
import os
from pathlib import Path
import re
import shutil
import subprocess
from datetime import datetime, timezone
import zipfile


def sha256_path(file_path):
    return hashlib.sha256(file_path.read_bytes()).hexdigest()


def check_identifiers(script_path):
    forbidden_names = {entry.casefold() for entry in dir(builtins)} | {
        entry.casefold() for entry in keyword.kwlist
    }
    syntax_tree = ast.parse(script_path.read_text())
    candidates = []
    for syntax_node in ast.walk(syntax_tree):
        if isinstance(syntax_node, ast.Name) and isinstance(syntax_node.ctx, ast.Store):
            candidates.append((syntax_node.id, syntax_node.lineno))
        elif isinstance(syntax_node, ast.arg):
            candidates.append((syntax_node.arg, syntax_node.lineno))
        elif isinstance(syntax_node, (ast.FunctionDef, ast.AsyncFunctionDef, ast.ClassDef)):
            candidates.append((syntax_node.name, syntax_node.lineno))
        elif isinstance(syntax_node, ast.alias):
            candidates.append((syntax_node.asname or syntax_node.name.split(".")[0], syntax_node.lineno))
    collisions = [f"{identifier}:{line_number}" for identifier, line_number in candidates
                  if identifier.casefold() in forbidden_names]
    if collisions:
        raise RuntimeError("Script identifier collisions: " + ", ".join(collisions))


def run_checked(command, environment=None):
    result = subprocess.run([str(argument) for argument in command], check=False,
                            capture_output=True, text=True, env=environment)
    if result.stdout:
        print(result.stdout.strip())
    if result.stderr:
        print(result.stderr.strip())
    result.check_returncode()
    return result.stdout.strip()


def main():
    argument_parser = argparse.ArgumentParser(description=__doc__)
    argument_parser.add_argument("--ksp-root", type=Path, required=True)
    argument_parser.add_argument("--install", action="store_true")
    arguments = argument_parser.parse_args()
    project_path = Path(__file__).resolve().parent
    check_identifiers(Path(__file__))
    game_root = arguments.ksp_root.resolve()
    managed_path = game_root / "KSP_x64_Data/Managed"
    fuels_dll = game_root / "GameData/RealFuels/Plugins/RealFuels.dll"
    harmony_dll = game_root / "GameData/000_Harmony/0Harmony.dll"
    expected_hash = re.search(r'SupportedHash = "([a-f0-9]{64})"',
                              (project_path / "src/Bootstrap.cs").read_text()).group(1)
    actual_hash = sha256_path(fuels_dll)
    if actual_hash != expected_hash:
        raise RuntimeError("Unsupported RealFuels binary: " + actual_hash)

    build_path = project_path / "build"
    package_path = project_path / "dist/GameData/RealFuelsSymmetryFix"
    build_path.mkdir(exist_ok=True)
    package_path.mkdir(parents=True, exist_ok=True)
    common_flags = ["mcs", "-sdk:4.8", "-langversion:7.2", "-warnaserror", "-optimize+"]
    regression_exe = build_path / "RegressionTests.exe"
    run_checked(common_flags + [f"-r:{harmony_dll}", f"-out:{regression_exe}",
                               project_path / "src/SymmetryWindowFix.cs",
                               project_path / "tests/RuntimeFixture.cs",
                               project_path / "tests/RegressionTests.cs"])
    test_environment = dict(os.environ)
    test_environment["MONO_PATH"] = str(harmony_dll.parent)
    regression_output = run_checked(["mono", regression_exe], test_environment)
    plugin_dll = package_path / "RealFuelsSymmetryFix.dll"
    references = [managed_path / "Assembly-CSharp.dll", managed_path / "UnityEngine.CoreModule.dll",
                  managed_path / "UnityEngine.IMGUIModule.dll", managed_path / "UnityEngine.UI.dll",
                  harmony_dll, fuels_dll]
    run_checked(common_flags + ["-target:library", f"-out:{plugin_dll}"]
                + [f"-r:{reference}" for reference in references]
                + sorted((project_path / "src").glob("*.cs")))
    probe_exe = build_path / "InstalledPatchProbe.exe"
    run_checked(common_flags + [f"-out:{probe_exe}"]
                + [f"-r:{reference}" for reference in references]
                + [project_path / "tests/InstalledPatchProbe.cs"])
    probe_environment = dict(os.environ)
    probe_environment["MONO_PATH"] = str(harmony_dll.parent)
    probe_output = run_checked(["mono", probe_exe, plugin_dll, game_root], probe_environment)
    for document_name in ("README.md", "LICENSE"):
        shutil.copy2(project_path / document_name, package_path / document_name)
    for metadata_path in (project_path / "GameData/RealFuelsSymmetryFix").iterdir():
        shutil.copy2(metadata_path, package_path / metadata_path.name)
    archive_path = project_path / "dist/RealFuelsSymmetryFix-1.0.0.zip"
    with zipfile.ZipFile(archive_path, "w", zipfile.ZIP_DEFLATED) as archive:
        for package_file in sorted(package_path.iterdir()):
            archive.write(package_file, package_file.relative_to(project_path / "dist"))
    archive_path.with_suffix(".zip.sha256").write_text(sha256_path(archive_path) + "  " + archive_path.name + "\n")
    report = {
        "checked_at_utc": datetime.now(timezone.utc).isoformat(),
        "real_fuels_sha256": actual_hash,
        "plugin_sha256": sha256_path(plugin_dll),
        "regression_result": regression_output,
        "installed_dll_hook_probe": probe_output,
        "script_identifier_audit": "pass (case-insensitive Python built-ins and keywords)",
        "compiled_against_installed_game": True,
        "in_game_rendering_verified": False,
        "game_files_replaced": False,
    }
    if arguments.install:
        install_path = game_root / "GameData/RealFuelsSymmetryFix"
        if install_path.exists():
            backup_path = project_path / "install-backups" / datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%S%fZ")
            shutil.copytree(install_path, backup_path / "RealFuelsSymmetryFix")
            report["previous_patch_backup"] = str(backup_path)
        install_path.mkdir(exist_ok=True)
        for package_file in package_path.iterdir():
            destination_path = install_path / package_file.name
            shutil.copy2(package_file, destination_path)
            if sha256_path(package_file) != sha256_path(destination_path):
                raise RuntimeError("Installed file hash mismatch: " + str(destination_path))
        if sha256_path(fuels_dll) != actual_hash:
            raise RuntimeError("RealFuels binary changed during installation.")
        report["installed_to"] = str(install_path)
    (project_path / "dist/validation-report.json").write_text(json.dumps(report, indent=2) + "\n")
    print(archive_path)
    if arguments.install:
        print("Installed. Restart KSP to activate the patch.")


if __name__ == "__main__":
    main()
