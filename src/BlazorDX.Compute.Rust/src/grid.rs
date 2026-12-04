//! Pure grid algorithms with no FFI concerns. Keeping the logic here, separate
//! from the `extern "C"` surface in `lib.rs`, means it can be unit-tested on the
//! host target and reasoned about without unsafe code.

/// Returns a permutation of row indices that orders `values` ascending (or
/// descending), keeping equal values in row order. NaN (a blank cell) is lower
/// than every number, as in .NET's `double.CompareTo`: calling it equal is not a
/// total order, which misplaces numbers and can make `sort_by` panic. Indices are
/// `u32` because grids never hold more than 4 billion rows and narrower indices
/// halve the marshaling cost across the wasm boundary.
pub fn sort_indices(values: &[f64], descending: bool) -> Vec<u32> {
    let mut order: Vec<u32> = (0..values.len() as u32).collect();
    order.sort_by(|&left, &right| {
        let (a, b) = (values[left as usize], values[right as usize]);
        let comparison = a
            .partial_cmp(&b)
            .unwrap_or_else(|| b.is_nan().cmp(&a.is_nan()));
        if descending {
            comparison.reverse()
        } else {
            comparison
        }
    });
    order
}

/// Returns the indices of every row whose value is greater than or equal to
/// `threshold`, preserving the original row order.
pub fn filter_indices_gte(values: &[f64], threshold: f64) -> Vec<u32> {
    values
        .iter()
        .enumerate()
        .filter(|(_, &value)| value >= threshold)
        .map(|(index, _)| index as u32)
        .collect()
}

/// Computes summary statistics over a column in a single pass, returned as
/// `[count, sum, min, max, mean]`. NaN values are ignored for sum/min/max/mean;
/// an empty column yields zero count and NaN statistics.
pub fn aggregate(values: &[f64]) -> [f64; 5] {
    let mut count = 0u64;
    let mut sum = 0.0;
    let mut min = f64::INFINITY;
    let mut max = f64::NEG_INFINITY;

    for &value in values {
        if value.is_nan() {
            continue;
        }
        count += 1;
        sum += value;
        if value < min {
            min = value;
        }
        if value > max {
            max = value;
        }
    }

    if count == 0 {
        return [0.0, 0.0, f64::NAN, f64::NAN, f64::NAN];
    }

    [count as f64, sum, min, max, sum / count as f64]
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn sorts_ascending_by_value() {
        let values = [3.0, 1.0, 2.0];
        assert_eq!(sort_indices(&values, false), vec![1, 2, 0]);
    }

    #[test]
    fn sorts_descending_by_value() {
        let values = [3.0, 1.0, 2.0];
        assert_eq!(sort_indices(&values, true), vec![0, 2, 1]);
    }

    #[test]
    fn filters_at_or_above_threshold() {
        let values = [10.0, 5.0, 20.0, 5.0];
        assert_eq!(filter_indices_gte(&values, 10.0), vec![0, 2]);
    }

    #[test]
    fn nan_sorts_below_every_number() {
        let values = [1.0, f64::NAN, 0.5, f64::NEG_INFINITY, f64::NAN];
        assert_eq!(sort_indices(&values, false), vec![1, 4, 3, 2, 0]);
        assert_eq!(sort_indices(&values, true), vec![0, 2, 3, 1, 4]);
    }

    // `sort_by` only notices an inconsistent order, and panics, in a longer column.
    #[test]
    fn a_long_column_with_nans_sorts_its_numbers() {
        let values: Vec<f64> = (0..1000)
            .map(|i| {
                if i * 7919 % 10 < 3 {
                    f64::NAN
                } else {
                    f64::from(i * 7919 % 997)
                }
            })
            .collect();
        let sorted: Vec<f64> = sort_indices(&values, false)
            .iter()
            .map(|&i| values[i as usize])
            .skip_while(|value| value.is_nan())
            .collect();
        assert!(sorted.windows(2).all(|pair| pair[0] <= pair[1]));
        assert_eq!(sorted.len(), 700);
    }

    #[test]
    fn aggregate_computes_summary_statistics() {
        let values = [2.0, 4.0, 6.0];
        let [count, sum, min, max, mean] = aggregate(&values);
        assert_eq!(count, 3.0);
        assert_eq!(sum, 12.0);
        assert_eq!(min, 2.0);
        assert_eq!(max, 6.0);
        assert_eq!(mean, 4.0);
    }
}
