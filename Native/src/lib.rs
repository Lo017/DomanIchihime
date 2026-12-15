use riichi::algo::shanten::calc_all;
use riichi::mjai::Event;
use riichi::state::PlayerState;
use std::panic::{catch_unwind, AssertUnwindSafe};
use std::slice;

fn encode(input: &[u8], actor: u8, kan: bool, obs: &mut [f32], mask: &mut [u8]) -> Result<(), ()> {
    if actor > 3 || input.is_empty() {
        return Err(());
    }
    let mut state = PlayerState::new(actor);
    for line in input.split(|&value| value == b'\n') {
        let event: Event = serde_json::from_slice(line).map_err(|_| ())?;
        state.update_with_keep_cans(&event, true).map_err(|_| ())?;
    }
    let (features, legal) = state.encode_obs(4, kan);
    if features.dim() != (1012, 34) || legal.len() != 46 {
        return Err(());
    }
    obs.copy_from_slice(features.as_slice().ok_or(())?);
    for (out, &valid) in mask.iter_mut().zip(legal.iter()) {
        *out = u8::from(valid);
    }
    Ok(())
}

#[unsafe(no_mangle)]
pub unsafe extern "C" fn doma_encode(
    input: *const u8,
    length: usize,
    actor: u8,
    kan: u8,
    obs: *mut f32,
    mask: *mut u8,
) -> i32 {
    if input.is_null() || length == 0 || length > 1_048_576 || obs.is_null() || mask.is_null() {
        return -1;
    }
    match catch_unwind(AssertUnwindSafe(|| unsafe {
        encode(
            slice::from_raw_parts(input, length),
            actor,
            kan != 0,
            slice::from_raw_parts_mut(obs, 1012 * 34),
            slice::from_raw_parts_mut(mask, 46),
        )
    })) {
        Ok(Ok(())) => 0,
        Ok(Err(())) => -2,
        Err(_) => -3,
    }
}

fn analyze(counts: &mut [u8; 34], effective: &mut [u8; 34]) -> i8 {
    if counts.iter().any(|&n| n > 4) {
        return -2;
    }
    let size: u8 = counts.iter().sum();
    if size > 13 || size % 3 != 1 {
        return -2;
    }
    let groups = size / 3;
    let current = calc_all(counts, groups);
    for tile in 0..34 {
        if counts[tile] == 4 {
            effective[tile] = 0;
            continue;
        }
        counts[tile] += 1;
        effective[tile] = u8::from(calc_all(counts, groups) < current);
        counts[tile] -= 1;
    }
    current
}

#[unsafe(no_mangle)]
pub unsafe extern "C" fn doma_analyze(counts: *mut [u8; 34], effective: *mut [u8; 34]) -> i8 {
    if counts.is_null() || effective.is_null() {
        return -2;
    }
    catch_unwind(AssertUnwindSafe(|| unsafe {
        analyze(&mut *counts, &mut *effective)
    }))
    .unwrap_or(-2)
}

#[cfg(test)]
mod tests {
    use serde_json::json;

    #[test]
    fn only_the_single_honor_completes_the_hand() {
        let mut counts = [0; 34];
        for tile in [0, 1, 2, 3, 4, 5, 9, 10, 11, 24, 25, 26, 27] {
            counts[tile] = 1;
        }
        let mut effective = [0; 34];
        assert_eq!(super::analyze(&mut counts, &mut effective), 0);
        assert_eq!(effective[27], 1);
        assert_eq!(effective.iter().sum::<u8>(), 1);
    }

    #[test]
    fn initial_draw_produces_discard_mask() {
        let unknown = ["?"; 13];
        let start = json!({
            "type": "start_kyoku",
            "bakaze": "E",
            "dora_marker": "P",
            "kyoku": 1,
            "honba": 0,
            "kyotaku": 0,
            "oya": 0,
            "scores": [25000,25000,25000,25000],
            "tehais": [
                ["1m","2m","3m","4m","5m","6m","7m","8m","9m","1p","2p","3p","4p"],
                unknown, unknown, unknown
            ]
        });
        let draw = json!({"type": "tsumo", "actor": 0, "pai": "1s"});
        let input = format!("{start}\n{draw}");
        let mut obs = vec![0.0; 1012 * 34];
        let mut mask = [0; 46];
        assert!(super::encode(input.as_bytes(), 0, false, &mut obs, &mut mask).is_ok());
        assert_eq!(mask[18], 1);
        assert_eq!(mask[33], 0);
        assert!(obs.iter().any(|&value| value != 0.0));
    }
}
