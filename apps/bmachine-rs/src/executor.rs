use std::path::{Path, PathBuf};
use std::process::{Command, Stdio};

pub struct ScriptExecutor;

#[allow(dead_code)]
impl ScriptExecutor {
    /// Menjalankan script master Python persis pola BatchViewModel.cs & batch_wrapper.py
    pub fn run_python_batch(
        target_script: &str,
        source_path: &str,
        master1: &str,
        master2: &str,
        master3: Option<&str>,
        output_base: &str,
        oke_base: &str,
        user_name: &str,
    ) -> Result<i32, String> {
        let base_dir = std::env::current_dir().unwrap_or_else(|_| PathBuf::from("."));
        let wrapper = base_dir.join("Scripts").join("batch_wrapper.py");

        let mut cmd = Command::new("python");
        cmd.arg(&wrapper)
            .arg("--target")
            .arg(target_script)
            .arg("--pilihan")
            .arg(source_path)
            .arg("--master")
            .arg(master1)
            .arg("--master2")
            .arg(master2)
            .arg("--output")
            .arg(output_base)
            .arg("--okebase")
            .arg(oke_base)
            .env("BMACHINE_USER_NAME", user_name)
            .stdout(Stdio::piped())
            .stderr(Stdio::piped());

        if let Some(m3) = master3 {
            if !m3.is_empty() {
                cmd.arg("--master3").arg(m3);
            }
        }

        // Item 14 (3 Des 2026): python console tanpa CREATE_NO_WINDOW
        // bikin console kedip di Windows; helper no-op di Linux.
        crate::platform::no_console_window(&mut cmd);
        match cmd.spawn() {
            Ok(mut child) => match child.wait() {
                Ok(status) => Ok(status.code().unwrap_or(-1)),
                Err(e) => Err(format!("Gagal menunggu proses python: {}", e)),
            },
            Err(e) => Err(format!("Gagal meluncurkan python: {}", e)),
        }
    }

    /// Menjalankan file Photoshop atau skrip JSX ke Photoshop
    pub fn open_in_photoshop(ps_path: Option<&str>, target_file: &str) -> Result<(), String> {
        if let Some(path) = ps_path {
            if Path::new(path).exists() {
                let mut cmd = Command::new(path);
                cmd.arg(target_file);
                // Item 14 (3 Des 2026): tanpa CREATE_NO_WINDOW, spawn
                // exe via `cmd /c start` di bawah bikin console kedip.
                crate::platform::no_console_window(&mut cmd);
                cmd.spawn()
                    .map_err(|e| format!("Gagal membuka via executable Photoshop: {}", e))?;
                return Ok(());
            }
        }

        // Fallback default Windows association (rundll32 / cmd start)
        let mut cmd = Command::new("cmd");
        cmd.args(&["/c", "start", "", target_file]);
        crate::platform::no_console_window(&mut cmd);
        cmd.spawn()
            .map_err(|e| format!("Gagal membuka default shell: {}", e))?;
        Ok(())
    }

    /// Menjalankan satu file .jsx di Photoshop — paritas C#
    /// `WindowsPlatformService.RunJsxInPhotoshop`:
    /// `photoshop.exe -r "<jsx>"` (flag `-r` = jalankan script di
    /// Photoshop yang sedang berjalan / ExtendScript remote).
    ///
    /// PR #10 (30 Nov 2026): handler eksekusi radial dulu HANYA toast
    /// "[Photoshop] Menjalankan: …" tanpa pernah menjalankan apa pun —
    /// abeng pilih item Photoshop, tidak ada respon. Kini spawn beneran.
    /// Spawn jalan di semua platform (Command::new); di Linux yang gagal
    /// hanyalah "exe tidak ada" — pemanggil wajib memeriksa dulu path
    /// Photoshop-nya (paritas C#: `IsExecutableValid`).
    pub fn run_jsx_in_photoshop(photoshop_path: &str, jsx_path: &Path) -> Result<(), String> {
        let mut cmd = Command::new(photoshop_path);
        cmd.arg("-r").arg(jsx_path);
        // Item 14 (3 Des 2026): CREATE_NO_WINDOW — Photoshop GUI
        // tidak kena efek, tapi konsistensi: semua spawn lewat helper.
        crate::platform::no_console_window(&mut cmd);
        cmd.spawn()
            .map_err(|e| {
                format!(
                    "Gagal meluncurkan Photoshop ({}): {}",
                    photoshop_path, e
                )
            })?;
        Ok(())
    }

    /// Menulis context JSON radial — paritas C#
    /// `RadialMenuViewModel.ExecuteScript` → `BmachineContextService`:
    /// `{"SourceFolders":[],"OutputBasePath":"","UseInput":false,
    /// "UseOutput":false}` ke temp `bmachine_context_<millis>_<pid>.json`
    /// (nama unik per pemanggilan supaya dua eksekusi berurutan tidak
    /// saling mengunci file yang sama). Pembaca script memakai file
    /// terbaru. Best-effort: pemanggil boleh mengabaikan Err.
    pub fn write_radial_context_json() -> Result<PathBuf, String> {
        let millis = std::time::SystemTime::now()
            .duration_since(std::time::UNIX_EPOCH)
            .map(|d| d.as_millis())
            .unwrap_or(0);
        let name = format!("bmachine_context_{}_{}.json", millis, std::process::id());
        let path = std::env::temp_dir().join(name);
        let json = "{\"SourceFolders\":[],\"OutputBasePath\":\"\",\"UseInput\":false,\"UseOutput\":false}";
        std::fs::write(&path, json).map_err(|e| format!("Gagal menulis context: {}", e))?;
        Ok(path)
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::io::Write;

    /// Fake "photoshop.exe": mencatat semua argumen ke file log.
    fn fake_photoshop(dir: &Path) -> PathBuf {
        let script = dir.join("fake-photoshop.sh");
        let log = dir.join("photoshop-calls.log");
        let mut f = std::fs::File::create(&script).unwrap();
        writeln!(f, "#!/bin/sh").unwrap();
        writeln!(f, "echo \"$@\" >> \"{}\"", log.display()).unwrap();
        drop(f);
        #[cfg(unix)]
        {
            use std::os::unix::fs::PermissionsExt;
            std::fs::set_permissions(&script, std::fs::Permissions::from_mode(0o755)).unwrap();
        }
        script
    }

    #[test]
    #[cfg(unix)]
    fn run_jsx_in_photoshop_spawns_with_minus_r() {
        // PR #10: flag -r (paritas C#) + path JSX diteruskan utuh.
        let dir = std::env::temp_dir().join(format!(
            "bmachine-pr10-test-{}",
            std::process::id()
        ));
        let _ = std::fs::create_dir_all(&dir);
        let ps = fake_photoshop(&dir);
        let jsx = dir.join("SEND-LOGO.jsx");
        std::fs::write(&jsx, "// dummy").unwrap();
        assert!(ScriptExecutor::run_jsx_in_photoshop(ps.to_str().unwrap(), &jsx).is_ok());
        // Spawn async — beri waktu proses fake selesai menulis log.
        for _ in 0..50 {
            if dir.join("photoshop-calls.log").exists() {
                break;
            }
            std::thread::sleep(std::time::Duration::from_millis(20));
        }
        let log = std::fs::read_to_string(dir.join("photoshop-calls.log")).unwrap();
        assert_eq!(log.trim(), format!("-r {}", jsx.display()));
        let _ = std::fs::remove_dir_all(&dir);
    }

    #[test]
    fn run_jsx_in_photoshop_missing_exe_is_error() {
        let r = ScriptExecutor::run_jsx_in_photoshop(
            "/tidak/ada/photoshop.exe",
            Path::new("/x/SEND-LOGO.jsx"),
        );
        assert!(r.is_err());
    }

    #[test]
    fn write_radial_context_json_writes_csharp_shape() {
        // Paritas C# ExecuteScript: 4 field, nama unik berprefix.
        let path = ScriptExecutor::write_radial_context_json().unwrap();
        assert!(path
            .file_name()
            .unwrap()
            .to_str()
            .unwrap()
            .starts_with("bmachine_context_"));
        let text = std::fs::read_to_string(&path).unwrap();
        let v: serde_json::Value = serde_json::from_str(&text).unwrap();
        assert_eq!(v["SourceFolders"], serde_json::json!([]));
        assert_eq!(v["OutputBasePath"], serde_json::json!(""));
        assert_eq!(v["UseInput"], serde_json::json!(false));
        assert_eq!(v["UseOutput"], serde_json::json!(false));
        let _ = std::fs::remove_file(&path);
    }
}
