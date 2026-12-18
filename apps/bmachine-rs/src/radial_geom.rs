//! Geometri ring radial — aturan pintah / split rule (abeng 27 Nov 20:03,
//! ref `~/workspace/radial-refs/8-layout.jpg`).
//!
//! Ring dibagi N segmen SAMA RATA sesuai jumlah item radial yang aktif
//! (2–12). Semua sudut, posisi tombol, busur wedge, dan garis pembatas
//! dihitung dari N di sini — bukan hardcode untuk 8 saja.
//!
//! Konvensi (sama seperti `ui/radial.slint` C#):
//! - Sudut diukur dari Utara (0°) searah jarum jam.
//! - Sektor `i` berpusat di `i * 360/N`, batasnya di `±180/N` dari pusat.
//! - Kanvas 320×320, pusat (160, 160); pelat (viewbox 200) berpusat
//!   (100, 100), R_luar = 100, R_dalam = 44; tombol 36×36 di R = 72.
//! - `wedge_path` memakai koordinat lokal pelat (pusat 100,100);
//!   `button_top_left` memakai koordinat kanvas (pusat 160,160).

/// Sudut satu segmen (derajat) untuk `n` segmen sama rata.
pub fn sector_angle_deg(n: usize) -> f64 {
    360.0 / n as f64
}

/// Nomor sektor (0..n-1) untuk sudut pointer `deg` (0° = Utara,
/// searah jarum jam, `deg` dalam [0, 360)).
pub fn sector_index(deg: f64, n: usize) -> usize {
    // Aturan referensi (pin radial-menu study): SATU garis pembagi
    // berlabuh tepat di 12 o'clock → batas sektor di kelipatan step,
    // pusat sektor di (i + 0.5)*step.
    let step = sector_angle_deg(n);
    let d = deg.rem_euclid(360.0);
    // +1e-9: boundary i*step bisa jatuh sedikit di bawah akibat
    // pembulatan float (mis. 3*113.333 = 339.9999) dan tanpa epsilon
    // poin tepat di garis masuk sektor sebelumnya.
    (((d / step) + 1e-9).floor() as usize).min(n - 1)
}

/// Titik pada lingkaran: `deg` diukur dari Utara, searah jarum jam.
pub fn point_on_circle(cx: f64, cy: f64, r: f64, deg_from_north: f64) -> (f64, f64) {
    let a = deg_from_north.to_radians();
    (cx + r * a.sin(), cy - r * a.cos())
}

/// Posisi kiri-atas tombol 36×36 untuk sektor `i` dari `n`
/// (koordinat kanvas 320×320, pusat 160,160, R = 72).
pub fn button_top_left(i: usize, n: usize) -> (f64, f64) {
    let step = sector_angle_deg(n);
    let (x, y) = point_on_circle(160.0, 160.0, 72.0, (i as f64 + 0.5) * step);
    (x - 18.0, y - 18.0)
}

/// Posisi kiri-atas tombol `size` px pada ring radius `r` untuk
/// sektor `i` dari `n` (koordinat kanvas 320x320, pusat 160,160).
/// Dipakai ring LUAR (layer): R=128, tombol 30px.
pub fn ring_button_top_left(i: usize, n: usize, r: f64, size: f64) -> (f64, f64) {
    let step = sector_angle_deg(n);
    let (x, y) = point_on_circle(160.0, 160.0, r, (i as f64 + 0.5) * step);
    (x - size / 2.0, y - size / 2.0)
}

fn fmt(v: f64) -> String {
    // Samakan format dengan perintah Path yang sudah ada ("61.73").
    // Hindari "-0.00" (sin 180° ≈ 1.2e-16 → -0.00 setelah pembulatan).
    let r = (v * 100.0).round() / 100.0;
    if r == 0.0 {
        "0.00".to_string()
    } else {
        format!("{r:.2}")
    }
}

fn fmt_num(v: f64) -> String {
    // Radius utuh ("152", bukan "152.00") — samakan gaya perintah
    // Path yang sudah ada ("A 100 100").
    if v.fract() == 0.0 {
        format!("{v:.0}")
    } else {
        fmt(v)
    }
}

/// Perintah SVG busur anular (wedge) yang berpusat di sudut
/// `center_deg` (0° = Utara, searah jarum jam) dengan bentang
/// `sweep_deg`, jari-jari dalam `r_in` dan luar `r_out` (koordinat
/// kanvas 320×320, pusat 160,160). Generalisasi `wedge_path` untuk
/// cincin LUAR submenu (R 104..152, ala C# PieWedge InnerRadius
/// 104 / OuterRadius 152): cincin utama = kasus khusus center =
/// i*step, sweep = step, r 44..100 (koordinat pelat 100,100).
/// sweep >= 360°: cincin penuh (dua busur 180° — busur 360° dari
/// satu titik ke titik yang sama tidak valid di SVG).
pub fn annular_wedge_path(center_deg: f64, sweep_deg: f64, r_in: f64, r_out: f64) -> String {
    if sweep_deg >= 360.0 {
        return format!(
            "M 160 {} A {} {} 0 1 1 160 {} A {} {} 0 1 1 160 {} L 160 {} A {} {} 0 1 0 160 {} A {} {} 0 1 0 160 {} Z",
            fmt(160.0 - r_out),
            fmt_num(r_out),
            fmt_num(r_out),
            fmt(160.0 + r_out),
            fmt_num(r_out),
            fmt_num(r_out),
            fmt(160.0 - r_out),
            fmt(160.0 - r_in),
            fmt_num(r_in),
            fmt_num(r_in),
            fmt(160.0 + r_in),
            fmt_num(r_in),
            fmt_num(r_in),
            fmt(160.0 - r_in)
        );
    }
    let a0 = center_deg - sweep_deg / 2.0;
    let a1 = center_deg + sweep_deg / 2.0;
    let (ox0, oy0) = point_on_circle(160.0, 160.0, r_out, a0);
    let (ox1, oy1) = point_on_circle(160.0, 160.0, r_out, a1);
    let (ix1, iy1) = point_on_circle(160.0, 160.0, r_in, a1);
    let (ix0, iy0) = point_on_circle(160.0, 160.0, r_in, a0);
    let large = if sweep_deg > 180.0 { 1 } else { 0 };
    format!(
        "M {} {} A {} {} 0 {} 1 {} {} L {} {} A {} {} 0 {} 0 {} {} Z",
        fmt(ox0),
        fmt(oy0),
        fmt_num(r_out),
        fmt_num(r_out),
        large,
        fmt(ox1),
        fmt(oy1),
        fmt(ix1),
        fmt(iy1),
        fmt_num(r_in),
        fmt_num(r_in),
        large,
        fmt(ix0),
        fmt(iy0)
    )
}

/// Sudut tampil item luar ke-`i` dari `n` (simetris 45° di sekitar
/// sudut induk, ala C# `BuildOuterSubmenu`).
pub fn outer_item_angle(parent_angle: f64, n: usize, i: usize) -> f64 {
    (parent_angle - 45.0 * (n as f64 - 1.0) / 2.0 + i as f64 * 45.0).rem_euclid(360.0)
}

/// Sudut rotasi teks tangensial ala C# `PlaceOuterItem`: teks
/// mengikuti lengkungan tapi tidak pernah terbalik (dibatasi
/// [-90°, 90°] — bawah (180°) jadi 0°, tetap tegak).
pub fn outer_text_rotation(angle_deg: f64) -> f64 {
    let mut rot = angle_deg.rem_euclid(360.0);
    if rot > 180.0 {
        rot -= 360.0;
    }
    if rot > 90.0 {
        rot -= 180.0;
    } else if rot < -90.0 {
        rot += 180.0;
    }
    rot
}

/// Semua geometri cincin luar submenu untuk `n` item di sekitar
/// sudut induk `parent_angle`: perintah wedge (R 104..152, bentang
/// 45°) + posisi kiri-atas kontainer teks 96×28 (pusat di R=128)
/// + rotasi tangensial teks. Siap didorong ke Slint.
pub struct OuterSubmenuGeometry {
    pub wedge_cmds: Vec<String>,
    pub text_x: Vec<f64>,
    pub text_y: Vec<f64>,
    pub text_rot: Vec<f64>,
}

pub fn outer_submenu_geometry(parent_angle: f64, n: usize) -> OuterSubmenuGeometry {
    let mut wedge_cmds = Vec::with_capacity(n);
    let mut text_x = Vec::with_capacity(n);
    let mut text_y = Vec::with_capacity(n);
    let mut text_rot = Vec::with_capacity(n);
    for i in 0..n {
        let ang = outer_item_angle(parent_angle, n, i);
        wedge_cmds.push(annular_wedge_path(ang, 45.0, 104.0, 152.0));
        let (cx, cy) = point_on_circle(160.0, 160.0, 128.0, ang);
        text_x.push(cx - 48.0);
        text_y.push(cy - 14.0);
        text_rot.push(outer_text_rotation(ang));
    }
    OuterSubmenuGeometry {
        wedge_cmds,
        text_x,
        text_y,
        text_rot,
    }
}

/// Perintah SVG busur anular (wedge) sektor `i` dari `n`
/// (koordinat lokal pelat 200×200, pusat 100,100, R 44..100).
/// Sama persis dengan 8 wedge hardcode di `ui/radial.slint` untuk n=8.
/// n=1: satu sektor = cincin penuh (dua busur 180° — busur 360°
/// dari satu titik ke titik yang sama tidak valid di SVG).
pub fn wedge_path(i: usize, n: usize) -> String {
    if n == 1 {
        return "M 100 0 A 100 100 0 1 1 100 200 A 100 100 0 1 1 100 0 L 100 56 A 44 44 0 1 0 100 144 A 44 44 0 1 0 100 56 Z"
            .to_string();
    }
    let step = sector_angle_deg(n);
    let a0 = i as f64 * step;
    let a1 = (i as f64 + 1.0) * step;
    let (ox0, oy0) = point_on_circle(100.0, 100.0, 100.0, a0);
    let (ox1, oy1) = point_on_circle(100.0, 100.0, 100.0, a1);
    let (ix1, iy1) = point_on_circle(100.0, 100.0, 44.0, a1);
    let (ix0, iy0) = point_on_circle(100.0, 100.0, 44.0, a0);
    let large = if step > 180.0 { 1 } else { 0 };
    format!(
        "M {} {} A 100 100 0 {} 1 {} {} L {} {} A 44 44 0 {} 0 {} {} Z",
        fmt(ox0),
        fmt(oy0),
        large,
        fmt(ox1),
        fmt(oy1),
        fmt(ix1),
        fmt(iy1),
        large,
        fmt(ix0),
        fmt(iy0)
    )
}

/// Busur tepi luar saja sektor `i` dari `n` (garis glow aksen di tepi
/// luar segmen aktif, ala ref 3a/2 — dipakai gaya Kaca/HUD).
/// n=1: lingkaran penuh (dua busur 180°).
pub fn wedge_arc_path(i: usize, n: usize) -> String {
    if n == 1 {
        return "M 100 0 A 100 100 0 1 1 100 200 A 100 100 0 1 1 100 0".to_string();
    }
    let step = sector_angle_deg(n);
    let a0 = i as f64 * step;
    let a1 = (i as f64 + 1.0) * step;
    let (ox0, oy0) = point_on_circle(100.0, 100.0, 100.0, a0);
    let (ox1, oy1) = point_on_circle(100.0, 100.0, 100.0, a1);
    let large = if step > 180.0 { 1 } else { 0 };
    format!(
        "M {} {} A 100 100 0 {} 1 {} {}",
        fmt(ox0),
        fmt(oy0),
        large,
        fmt(ox1),
        fmt(oy1)
    )
}

/// Perintah SVG garis pembatas antar-sektor (dari R_dalam ke R_luar
/// di tiap batas sektor; koordinat lokal pelat).
/// n=1: tanpa pembatas (satu sektor penuh, tidak ada batas).
pub fn divider_commands(n: usize) -> String {
    if n == 1 {
        return String::new();
    }
    let step = sector_angle_deg(n);
    (0..n)
        .map(|i| {
            let b = i as f64 * step;
            let (ix, iy) = point_on_circle(100.0, 100.0, 44.0, b);
            let (ox, oy) = point_on_circle(100.0, 100.0, 100.0, b);
            format!("M {} {} L {} {}", fmt(ix), fmt(iy), fmt(ox), fmt(oy))
        })
        .collect::<Vec<_>>()
        .join(" ")
}

/// Semua geometri ring untuk `n` segmen, siap didorong ke Slint.
pub struct RadialGeometry {
    pub wedge_cmds: Vec<String>,
    pub arc_cmds: Vec<String>,
    pub divider_cmds: String,
    pub btn_x: Vec<f64>,
    pub btn_y: Vec<f64>,
}

pub fn radial_geometry(n: usize) -> RadialGeometry {
    let wedge_cmds = (0..n).map(|i| wedge_path(i, n)).collect();
    let arc_cmds = (0..n).map(|i| wedge_arc_path(i, n)).collect();
    let divider_cmds = divider_commands(n);
    // Posisi tombol dibulatkan ke piksel utuh — konvensi btn-x/btn-y
    // hardcode lama (72·sin45° = 50,91 dibulatkan jadi 51 → 193px).
    let (btn_x, btn_y): (Vec<f64>, Vec<f64>) = (0..n)
        .map(|i| {
            let (x, y) = button_top_left(i, n);
            (x.round(), y.round())
        })
        .unzip();
    RadialGeometry {
        wedge_cmds,
        arc_cmds,
        divider_cmds,
        btn_x,
        btn_y,
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    const NS: [usize; 9] = [2, 3, 4, 5, 6, 8, 9, 10, 12];

    #[test]
    fn sector_angles_sum_to_360_for_all_supported_counts() {
        for &n in &NS {
            let step = sector_angle_deg(n);
            assert!((step * n as f64 - 360.0).abs() < 1e-9, "n={n}");
        }
    }

    #[test]
    fn sector_index_covers_full_circle_without_gaps() {
        for &n in &NS {
            // Titik tengah sektor = (i + 0.5)·step (batas di kelipatan
            // step — garis pembagi berlabuh di 12 o'clock).
            let step = sector_angle_deg(n);
            for i in 0..n {
                let center = (i as f64 + 0.5) * step;
                assert_eq!(sector_index(center, n), i, "n={n} i={i}");
            }
            // Tepat di batas (i·step) masuk sektor i (garis = awal sektor).
            for i in 0..n {
                let boundary = i as f64 * step;
                assert_eq!(sector_index(boundary, n), i, "n={n} i={i}");
            }
            assert_eq!(sector_index(0.0, n), 0);
            // 359,9° ada di sektor TERAKHIR (batas 0° = awal sektor 0).
            assert_eq!(sector_index(359.9, n), n - 1);
        }
    }

    #[test]
    fn buttons_sit_on_the_ring_circle() {
        for &n in &NS {
            for i in 0..n {
                let (x, y) = button_top_left(i, n);
                // Pusat tombol = top-left + 18.
                let dx = (x + 18.0) - 160.0;
                let dy = (y + 18.0) - 160.0;
                let dist = (dx * dx + dy * dy).sqrt();
                assert!((dist - 72.0).abs() < 0.01, "n={n} i={i} dist={dist}");
            }
        }
    }

    #[test]
    fn n8_buttons_follow_sector_centers() {
        // Aturan referensi: pusat sektor = (i + 0.5)·45°, tombol
        // dibulatkan ke piksel utuh. Nilai dihitung dari rumus yang
        // sama supaya tidak rapuh terhadap pembulatan manual.
        let g = radial_geometry(8);
        for i in 0..8 {
            let a = (i as f64 + 0.5) * 45.0;
            let rad = a.to_radians();
            let ex = (160.0 + 72.0 * rad.sin() - 18.0).round();
            let ey = (160.0 - 72.0 * rad.cos() - 18.0).round();
            assert!((g.btn_x[i] - ex).abs() < 0.01, "btn {i} x");
            assert!((g.btn_y[i] - ey).abs() < 0.01, "btn {i} y");
        }
    }

    #[test]
    fn wedge_and_divider_counts_follow_n() {
        for &n in &NS {
            let g = radial_geometry(n);
            assert_eq!(g.wedge_cmds.len(), n, "n={n}");
            assert_eq!(g.arc_cmds.len(), n, "n={n}");
            assert_eq!(g.btn_x.len(), n, "n={n}");
            assert_eq!(g.btn_y.len(), n, "n={n}");
            // Satu garis "M..L.." per batas sektor.
            assert_eq!(g.divider_cmds.matches('M').count(), n, "n={n}");
            // Tiap wedge valid: diawali M, berisi 2 busur, diakhiri Z.
            for cmd in &g.wedge_cmds {
                assert!(cmd.starts_with("M "), "n={n}: {cmd}");
                assert!(cmd.ends_with(" Z"), "n={n}: {cmd}");
                assert_eq!(cmd.matches('A').count(), 2, "n={n}: {cmd}");
            }
        }
    }

    #[test]
    fn n1_is_full_annulus_without_divider() {
        // Satu slot terlihat: tombol di Utara, wedge cincin penuh,
        // tanpa garis pembatas.
        let g = radial_geometry(1);
        assert_eq!(g.wedge_cmds.len(), 1);
        assert_eq!(g.arc_cmds.len(), 1);
        assert!(g.wedge_cmds[0].starts_with("M 100 0"));
        assert!(g.wedge_cmds[0].ends_with(" Z"));
        assert_eq!(g.wedge_cmds[0].matches('A').count(), 4);
        assert_eq!(g.divider_cmds, "");
        assert!((g.btn_x[0] - 142.0).abs() < 0.01 && (g.btn_y[0] - 214.0).abs() < 0.01);
    }

    #[test]
    fn n4_splits_into_quadrants() {
        // N=4: tombol di Utara/Timur/Selatan/Barat, sudut 90°.
        assert_eq!(sector_angle_deg(4), 90.0);
        let g = radial_geometry(4);
        let (x0, y0) = (g.btn_x[0], g.btn_y[0]);
        let (x1, y1) = (g.btn_x[1], g.btn_y[1]);
        let (x2, y2) = (g.btn_x[2], g.btn_y[2]);
        let (x3, y3) = (g.btn_x[3], g.btn_y[3]);
        // Pusat sektor 45°/135°/225°/315° (garis pembagi di 0°=Utara).
        assert!((x0 - 193.0).abs() < 0.01 && (y0 - 91.0).abs() < 0.01);
        assert!((x1 - 193.0).abs() < 0.01 && (y1 - 193.0).abs() < 0.01);
        assert!((x2 - 91.0).abs() < 0.01 && (y2 - 193.0).abs() < 0.01);
        assert!((x3 - 91.0).abs() < 0.01 && (y3 - 91.0).abs() < 0.01);
        assert_eq!(sector_index(45.0, 4), 0);
        assert_eq!(sector_index(135.0, 4), 1);
        assert_eq!(sector_index(225.0, 4), 2);
        assert_eq!(sector_index(315.0, 4), 3);
    }

    #[test]
    fn outer_wedge_north_matches_csharp_radii() {
        // Wedge Utara (pusat 0°, bentang 45°, R 104..152): titik
        // luar di ±22.5° dari Utara, titik dalam di R=104.
        // cos 22.5° = 0.9239, sin 22.5° = 0.3827.
        assert_eq!(
            annular_wedge_path(0.0, 45.0, 104.0, 152.0),
            "M 101.83 19.57 A 152 152 0 0 1 218.17 19.57 L 199.80 63.92 A 104 104 0 0 0 120.20 63.92 Z"
        );
        // Wedge valid: diawali M, 2 busur, diakhiri Z; semua titik
        // di dalam kanvas 320×320.
        for &(c, s) in &[(0.0, 45.0), (90.0, 45.0), (180.0, 45.0), (270.0, 45.0), (45.0, 45.0)] {
            let cmd = annular_wedge_path(c, s, 104.0, 152.0);
            assert!(cmd.starts_with("M "), "{cmd}");
            assert!(cmd.ends_with(" Z"), "{cmd}");
            assert_eq!(cmd.matches('A').count(), 2, "{cmd}");
        }
        // Cincin penuh (sweep 360°): 4 busur 180°.
        let full = annular_wedge_path(0.0, 360.0, 104.0, 152.0);
        assert_eq!(full.matches('A').count(), 4, "{full}");
        assert!(full.ends_with(" Z"), "{full}");
    }

    #[test]
    fn outer_text_rotation_keeps_text_upright() {
        // Sama persis dengan C# PlaceOuterItem.
        assert_eq!(outer_text_rotation(0.0), 0.0);
        assert_eq!(outer_text_rotation(45.0), 45.0);
        assert_eq!(outer_text_rotation(90.0), 90.0);
        assert_eq!(outer_text_rotation(135.0), -45.0);
        assert_eq!(outer_text_rotation(180.0), 0.0);
        assert_eq!(outer_text_rotation(225.0), 45.0);
        assert_eq!(outer_text_rotation(270.0), -90.0);
        assert_eq!(outer_text_rotation(315.0), -45.0);
        assert_eq!(outer_text_rotation(337.5), -22.5);
    }

    #[test]
    fn outer_item_angles_symmetric_around_parent() {
        // TOOLBOX di 90° (Timur), 5 anggota: 0/45/90/135/180.
        let angs: Vec<f64> = (0..5).map(|i| outer_item_angle(90.0, 5, i)).collect();
        assert_eq!(angs, vec![0.0, 45.0, 90.0, 135.0, 180.0]);
        // SEND-LOGO di 0° (Utara), 2 tab: 337.5 / 22.5.
        assert_eq!(outer_item_angle(0.0, 2, 0), 337.5);
        assert_eq!(outer_item_angle(0.0, 2, 1), 22.5);
        // 1 item = tepat di sudut induk.
        assert_eq!(outer_item_angle(90.0, 1, 0), 90.0);
    }

    #[test]
    fn outer_submenu_geometry_toolbox_five_wedges() {
        // TOOLBOX di 90°, 5 anggota: 5 wedge + 5 posisi teks +
        // 5 rotasi; item tengah (idx 2) di Timur persis.
        let g = outer_submenu_geometry(90.0, 5);
        assert_eq!(g.wedge_cmds.len(), 5);
        assert_eq!(g.text_x.len(), 5);
        assert_eq!(g.text_y.len(), 5);
        assert_eq!(g.text_rot.len(), 5);
        // Teks item Timur: pusat (288, 160) → kontainer 96×28
        // kiri-atas (240, 146), rotasi 90° (tegak mengikuti busur).
        assert!((g.text_x[2] - 240.0).abs() < 0.01, "x={}", g.text_x[2]);
        assert!((g.text_y[2] - 146.0).abs() < 0.01, "y={}", g.text_y[2]);
        assert_eq!(g.text_rot[2], 90.0);
        // Teks item Utara: pusat (160, 32) → (112, 18), rotasi 0°.
        assert!((g.text_x[0] - 112.0).abs() < 0.01, "x={}", g.text_x[0]);
        assert!((g.text_y[0] - 18.0).abs() < 0.01, "y={}", g.text_y[0]);
        assert_eq!(g.text_rot[0], 0.0);
        // Kontainer teks 96×28 dirotasi tangensial: kotak yang
        // terotasi harus tetap di dalam kanvas 320×320 (kotak boleh
        // menjorok melewati tepi wedge — C# pun ClipToBounds=False —
        // tapi tidak boleh terpotong kanvas). Setengah-bentang
        // kotak terotasi: ex = |48·cos θ| + |14·sin θ|,
        // ey = |48·sin θ| + |14·cos θ|.
        for i in 0..5 {
            let rot = g.text_rot[i].to_radians();
            let ex = 48.0 * rot.cos().abs() + 14.0 * rot.sin().abs();
            let ey = 48.0 * rot.sin().abs() + 14.0 * rot.cos().abs();
            let cx = g.text_x[i] + 48.0;
            let cy = g.text_y[i] + 14.0;
            assert!(cx - ex >= 0.0 && cx + ex <= 320.0, "i={i} x");
            assert!(cy - ey >= 0.0 && cy + ey <= 320.0, "i={i} y");
        }
        // n=0: geometri kosong (submenu tanpa item tidak dirender).
        let empty = outer_submenu_geometry(90.0, 0);
        assert!(empty.wedge_cmds.is_empty());
    }
}
