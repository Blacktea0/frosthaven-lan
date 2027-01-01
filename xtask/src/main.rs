//! Workspace tasks. Programs are executed directly; no command shell is involved.
#[path = "../../src/config.rs"]
mod config;
#[path = "../../src/discovery.rs"]
#[allow(dead_code)]
mod discovery;
#[path = "../../src/win.rs"]
mod win;
use std::{
    env, fs,
    path::{Path, PathBuf},
    process::Command,
};
type Result<T> = std::result::Result<T, Box<dyn std::error::Error>>;

fn run(mut command: Command) -> Result<()> {
    let label = command.get_program().to_string_lossy().into_owned();
    let status = command.status()?;
    if !status.success() {
        return Err(format!("{label} failed: {status}").into());
    }
    Ok(())
}
fn root() -> PathBuf {
    Path::new(env!("CARGO_MANIFEST_DIR"))
        .parent()
        .unwrap()
        .to_path_buf()
}

fn parse_package_version(manifest: &str) -> Result<String> {
    let mut in_package = false;
    for raw in manifest.lines() {
        let line = raw.trim();
        if line.starts_with('[') && line.ends_with(']') {
            in_package = line == "[package]";
            continue;
        }
        if !in_package {
            continue;
        }
        if let Some(rest) = line.strip_prefix("version") {
            let rest = rest.trim_start();
            if let Some(rest) = rest.strip_prefix('=') {
                let value = rest.trim();
                if let Some(inner) = value.strip_prefix('"').and_then(|v| v.strip_suffix('"')) {
                    if !inner.is_empty()
                        && inner
                            .bytes()
                            .all(|b| b.is_ascii_alphanumeric() || matches!(b, b'.' | b'-' | b'+'))
                    {
                        return Ok(inner.to_string());
                    }
                    return Err(format!("Invalid Cargo.toml version: {inner}").into());
                }
            }
        }
    }
    Err("Package version not found in Cargo.toml".into())
}

fn package_version(root: &Path) -> Result<String> {
    let manifest = fs::read_to_string(root.join("Cargo.toml"))?;
    parse_package_version(&manifest)
}

fn write_plugin_version_file(root: &Path) -> Result<PathBuf> {
    let version = package_version(root)?;
    let target = root.join("target");
    fs::create_dir_all(&target)?;
    let path = target.join("PluginVersion.cs");
    fs::write(
        &path,
        format!(
            "using System.Reflection;\n[assembly: AssemblyInformationalVersion(\"{version}\")]\n"
        ),
    )?;
    Ok(path)
}

fn build(root: &Path) -> Result<()> {
    if !win::game_pids()?.is_empty() {
        return Err("Close Frosthaven before rebuilding loaded DLLs".into());
    }
    let csc = PathBuf::from(env::var_os("WINDIR").ok_or("WINDIR is missing")?)
        .join(r"Microsoft.NET\Framework64\v4.0.30319\csc.exe");
    if !csc.is_file() {
        return Err(format!("C# compiler not found: {}", csc.display()).into());
    }
    let version_info = write_plugin_version_file(root)?;
    let dist = root.join("dist");
    println!("Game compatibility: runtime structural discovery; no fixed hash allowlist");
    fs::create_dir_all(&dist)?;
    fs::copy(
        root.join("vendor/harmony/LICENSE"),
        dist.join("Harmony-LICENSE.txt"),
    )?;
    fs::copy(
        root.join("vendor/harmony/0Harmony.dll"),
        dist.join("0Harmony.dll"),
    )?;
    for (output, sources) in [
        (
            "Bootstrap.dll",
            vec![
                "managed/Bootstrap.cs",
                "managed/Session.cs",
                "managed/DiagnosticTrace.cs",
            ],
        ),
        (
            "LanPayload.dll",
            vec![
                "managed/Payload.cs",
                "managed/LanChannels.cs",
                "managed/LanAvatarQuality.cs",
                "managed/LanHostConfirmation.cs",
                "managed/LanCampaignConfirmation.cs",
                "managed/LanRespecPerks.cs",
                "managed/LanItemTransfer.cs",
                "managed/LanResourceClicks.cs",
                "managed/LanCardReset.cs",
                "managed/LanMerchantStock.cs",
                "managed/LanTeamCards.cs",
                "managed/LanText.cs",
                "managed/LanCopy.cs",
                "managed/LanUi.cs",
                "managed/RuntimeAssemblies.cs",
                "managed/PatchDiscovery.cs",
            ],
        ),
    ] {
        let mut command = Command::new(&csc);
        command
            .current_dir(root)
            .args(["/nologo", "/utf8output", "/platform:x64"])
            .arg("/target:library")
            .arg(format!("/out:{}", dist.join(output).display()));
        if output == "LanPayload.dll" {
            command.arg(format!("/r:{}", dist.join("0Harmony.dll").display()));
            command.arg(format!("/r:{}", dist.join("Bootstrap.dll").display()));
        }
        command.arg(&version_info);
        for source in sources {
            // Framework csc interprets relative forward slashes as options and
            // cannot read canonicalize()'s Windows verbatim (\\?\) paths.
            command.arg(root.join(source.replace('/', "\\")));
        }
        run(command)?;
    }
    let mut cargo = Command::new(env::var_os("CARGO").unwrap_or_else(|| "cargo".into()));
    let target = root.join("target");
    cargo
        .current_dir(root)
        .env("CARGO_TARGET_DIR", &target)
        .args(["build", "--locked", "--package", "frosthaven-lan"]);
    cargo.arg("--release");
    run(cargo)?;
    fs::copy(
        target.join("release/lanbridge.dll"),
        dist.join("LanBridge.dll"),
    )?;
    fs::copy(
        target.join("release/frosthaven-lan.exe"),
        dist.join("frosthaven-lan.exe"),
    )?;
    println!("Complete runtime built in {}", dist.display());
    Ok(())
}
fn test_managed(root: &Path) -> Result<()> {
    let csc = PathBuf::from(env::var_os("WINDIR").ok_or("WINDIR is missing")?)
        .join(r"Microsoft.NET\Framework64\v4.0.30319\csc.exe");
    let version_info = write_plugin_version_file(root)?;
    fs::copy(
        root.join("vendor/harmony/0Harmony.dll"),
        root.join("target/0Harmony.dll"),
    )?;
    for (test, source) in [
        ("RuntimeAssembliesTests", "RuntimeAssemblies"),
        ("PatchDiscoveryTests", "PatchDiscovery"),
        ("SessionTests", "Session"),
        ("LanCopyTests", "LanCopy"),
        ("LanUiTests", "LanUi"),
        ("LanChannelsTests", "LanChannels"),
        ("LanAvatarQualityTests", "LanAvatarQuality"),
        ("LanCampaignConfirmationTests", "LanCampaignConfirmation"),
        ("LanRespecPerksTests", "LanRespecPerks"),
        ("LanItemTransferTests", "LanItemTransfer"),
        ("LanMerchantStockTests", "LanMerchantStock"),
        ("LanTeamCardsTests", "LanTeamCards"),
    ] {
        let output = root.join(format!("target/{test}.exe"));
        let mut compiler = Command::new(&csc);
        compiler
            .args(["/nologo", "/utf8output"])
            .arg(format!("/out:{}", output.display()))
            .arg(root.join(format!("managed\\{source}.cs")))
            .arg(root.join(format!("tools\\tests\\{test}.cs")));
        if source == "Session" {
            compiler.arg(root.join(r"managed\DiagnosticTrace.cs"));
        }
        if test == "LanCopyTests" || test == "LanUiTests" {
            compiler.arg(&version_info);
        }
        if test == "LanUiTests" {
            compiler
                .arg(root.join(r"managed\LanCopy.cs"))
                .arg(root.join(r"managed\LanText.cs"))
                .arg(format!("/r:{}", root.join("target/0Harmony.dll").display()));
        }
        if test == "LanItemTransferTests" {
            compiler.arg(root.join(r"managed\LanResourceClicks.cs"));
            compiler.arg(root.join(r"managed\LanCardReset.cs"));
        }
        if test == "LanChannelsTests"
            || test == "LanAvatarQualityTests"
            || test == "LanCampaignConfirmationTests"
            || test == "LanRespecPerksTests"
            || test == "LanItemTransferTests"
            || test == "LanMerchantStockTests"
            || test == "LanTeamCardsTests"
            || test == "PatchDiscoveryTests"
        {
            compiler.arg(format!("/r:{}", root.join("target/0Harmony.dll").display()));
        }
        if test == "LanChannelsTests"
            || test == "LanAvatarQualityTests"
            || test == "LanCampaignConfirmationTests"
            || test == "LanRespecPerksTests"
        {
            compiler.arg(root.join(r"managed\PatchDiscovery.cs"));
        }
        if test == "LanCampaignConfirmationTests" {
            compiler
                .arg("/optimize+")
                .arg(root.join(r"managed\LanHostConfirmation.cs"));
        }
        run(compiler)?;
        let mut test = Command::new(output);
        test.current_dir(root);
        run(test)?;
    }
    let fixture = root.join("target/SessionInterop.exe");
    let mut compiler = Command::new(&csc);
    compiler
        .args(["/nologo", "/utf8output"])
        .arg(format!("/out:{}", fixture.display()))
        .arg(root.join(r"managed\Session.cs"))
        .arg(root.join(r"managed\DiagnosticTrace.cs"))
        .arg(root.join(r"tools\tests\SessionInterop.cs"));
    run(compiler)?;
    let native = root.join("target/SessionInteropNative.exe");
    let rustc = PathBuf::from(env::var_os("CARGO").unwrap_or_else(|| "cargo.exe".into()))
        .with_file_name("rustc.exe");
    let mut compiler = Command::new(rustc);
    compiler
        .args(["--edition=2021", "-C", "target-feature=+crt-static"])
        .arg(root.join("tools/tests/SessionInterop.rs"))
        .arg("-o")
        .arg(&native);
    run(compiler)?;
    let mut test = Command::new(native);
    test.arg(fixture);
    run(test)?;
    Ok(())
}

fn package(root: &Path) -> Result<()> {
    build(root)?;
    let mut command = Command::new("powershell.exe");
    command.current_dir(root).args([
        "-NoProfile",
        "-NonInteractive",
        "-File",
        "tools/package.ps1",
    ]);
    run(command)
}
fn tool(root: &Path, command: &str, args: &[String]) -> Result<()> {
    let exe = root.join("dist/frosthaven-lan.exe");
    if !exe.is_file() {
        return Err("Run cargo xtask build first".into());
    }
    let mut process = Command::new(exe);
    process.current_dir(root).arg(command).args(args);
    run(process)
}
fn main() {
    let result = (|| -> Result<()> {
        let root = root();
        let args: Vec<String> = env::args().skip(1).collect();
        match args.first().map(String::as_str) {
            Some("build") if args.len() == 1 => build(&root),
            Some("test-managed") if args.len() == 1 => test_managed(&root),
            Some("package") if args.len() == 1 => package(&root),
            Some("run") if args.len() == 1 => {
                if !win::game_pids()?.is_empty() {
                    return Err("Frosthaven is already running. Close all game instances manually, then reopen this tool.".into());
                }
                build(&root)?;
                tool(&root, "start", &[])
            }
            Some("verify") if args.len() == 1 => tool(&root, "verify", &[]),
            Some("locate") if args.len() == 1 => {
                println!("{}", discovery::locate()?.display());
                Ok(())
            }
            Some("command") if args.len() > 1 => tool(&root, "command", &args[1..]),
            None | Some("help" | "--help" | "-h") => {
                println!("cargo xtask build\ncargo xtask test-managed\ncargo xtask package\ncargo xtask run\ncargo xtask locate\ncargo xtask verify\ncargo xtask command <status|steam-status|restore>");
                Ok(())
            }
            _ => Err("Unknown task or invalid arguments; use cargo xtask help".into()),
        }
    })();
    if let Err(error) = result {
        eprintln!("{error}");
        std::process::exit(1);
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn parses_standard_and_prerelease_package_versions() {
        let manifest = "[package]\nname = \"frosthaven-lan\"\nversion = \"0.6.1\"\n[dependencies]\nversion = \"9.9.9\"\n";
        assert_eq!(parse_package_version(manifest).unwrap(), "0.6.1");

        let extra = "[package]\nname = \"frosthaven-lan\"\nversion = \"0.6.1-extra\"\n";
        assert_eq!(parse_package_version(extra).unwrap(), "0.6.1-extra");

        assert!(parse_package_version("[package]\nname = \"x\"\n").is_err());
        assert!(parse_package_version("[package]\nversion = \"0.6.1\\\"bad\"\n").is_err());
        assert!(!package_version(&root()).unwrap().is_empty());
    }
}
