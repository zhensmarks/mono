pub const MIN_SPLASH_VISIBLE: std::time::Duration = std::time::Duration::from_millis(800);

/// Advance only after readiness, the required visible time, and an actual frame.
/// 0 = loading frame rendered, 1 = ready state rendered, 2 = handed off.
pub fn next_rendered_frame_phase(phase: u8, startup_ready: bool, minimum_visible_elapsed: bool) -> u8 {
    match phase {
        0 if startup_ready => 1,
        1 if startup_ready && minimum_visible_elapsed => 2,
        other => other,
    }
}

#[cfg(test)]
mod tests {
    use super::next_rendered_frame_phase;

    #[test]
    fn splash_does_not_advance_before_startup_is_ready() {
        assert_eq!(next_rendered_frame_phase(0, false, false), 0);
        assert_eq!(next_rendered_frame_phase(1, false, true), 1);
    }

    #[test]
    fn dashboard_handoff_waits_for_minimum_visible_time() {
        assert_eq!(next_rendered_frame_phase(0, true, false), 1);
        assert_eq!(next_rendered_frame_phase(1, true, false), 1);
        assert_eq!(next_rendered_frame_phase(1, true, true), 2);
        assert_eq!(next_rendered_frame_phase(2, true, true), 2);
    }
}
