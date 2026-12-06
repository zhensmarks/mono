//! Kirim laporan bug sebagai GitHub Issue (repo zhensmarks/mono).
//!
//! Token PAT fine-grained (Issues: Read+Write saja, repo zhensmarks/mono
//! saja) disuntik saat build release via env compile-time
//! `BMACHINE_ISSUE_TOKEN` (GitHub Actions secret — lihat
//! `.github/workflows/release-bmachine.yml`). Token TIDAK pernah di-hardcode,
//! TIDAK dibaca dari file, TIDAK dibaca dari runtime env. Build tanpa
//! secret (debug/VM) berarti pengiriman GitHub dilewati diam-diam dan
//! laporan tetap tersimpan lokal (lihat `issue_token`).
//!
//! Pengiriman jalan di thread latar (blocking reqwest, timeout 15 detik)
//! supaya UI tidak freeze — pola yang sama dengan fetch Trello
//! (`fetch_trello_boards_in_background` di `src/main.rs`).

/// URL API pembuatan issue di repo zhensmarks/mono.
pub const ISSUES_API_URL: &str = "https://api.github.com/repos/zhensmarks/mono/issues";

/// Token yang disuntik saat compile; `None` bila build tanpa secret
/// (debug/VM) atau secret kosong.
pub fn issue_token() -> Option<&'static str> {
    effective_token(option_env!("BMACHINE_ISSUE_TOKEN"))
}

/// Saring token mentah: `None` / kosong / spasi saja → `None`.
pub fn effective_token(raw: Option<&str>) -> Option<&str> {
    match raw {
        Some(t) if !t.trim().is_empty() => Some(t),
        _ => None,
    }
}

/// Isi issue: detail dari user + footer info app (versi + OS).
pub fn build_issue_body(detail: &str, app_version: &str) -> String {
    format!(
        "{}\n\n---\nBmaSlint {} ({})",
        detail.trim(),
        app_version,
        std::env::consts::OS
    )
}

/// Payload JSON untuk POST /issues.
pub fn build_issue_payload(title: &str, detail: &str, app_version: &str) -> serde_json::Value {
    serde_json::json!({
        "title": title,
        "body": build_issue_body(detail, app_version),
    })
}

/// Kirim issue ke GitHub. `Ok(())` = HTTP 201 Created; `Err` = jaringan /
/// HTTP non-201 (pesan berisi status + potongan jawaban API, TANPA token).
/// Dipanggil dari thread latar — JANGAN dari UI thread (blocking).
pub fn submit_issue(title: &str, detail: &str, app_version: &str) -> Result<(), String> {
    let token = issue_token().ok_or_else(|| "Token GitHub tidak ada di build ini".to_string())?;
    let client = reqwest::blocking::Client::builder()
        .timeout(std::time::Duration::from_secs(15))
        .user_agent("BMachine")
        .build()
        .map_err(|e| e.to_string())?;
    let res = client
        .post(ISSUES_API_URL)
        .header("Authorization", format!("Bearer {}", token))
        .header("Accept", "application/vnd.github+json")
        .json(&build_issue_payload(title, detail, app_version))
        .send()
        .map_err(|e| format!("GitHub tidak terjangkau: {}", e))?;
    if res.status().as_u16() == 201 {
        Ok(())
    } else {
        let status = res.status();
        let text = res.text().unwrap_or_default();
        let snippet: String = text.chars().take(200).collect();
        Err(format!("GitHub menjawab HTTP {}: {}", status, snippet))
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn effective_token_filters_empty() {
        assert_eq!(effective_token(None), None);
        assert_eq!(effective_token(Some("")), None);
        assert_eq!(effective_token(Some("   ")), None);
        assert_eq!(effective_token(Some("ghp_abc")), Some("ghp_abc"));
    }

    #[test]
    fn issue_body_contains_detail_version_os() {
        let body = build_issue_body("  Tombol X tidak jalan  ", "15.15.3");
        assert!(body.starts_with("Tombol X tidak jalan"));
        assert!(body.contains("BmaSlint 15.15.3"));
        assert!(body.contains(std::env::consts::OS));
    }

    #[test]
    fn issue_payload_shape() {
        let payload = build_issue_payload("Judul bug", "Detailnya", "15.15.3");
        assert_eq!(payload["title"], "Judul bug");
        let body = payload["body"].as_str().expect("body string");
        assert!(body.contains("Detailnya"));
        assert!(body.contains("BmaSlint 15.15.3"));
    }
}
