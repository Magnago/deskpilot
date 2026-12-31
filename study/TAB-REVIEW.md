# In-page review lab

Open TabReviewLab.html locally in Chrome. Short has three tabs and Extended has five. Use New values before each trial. The second tab loads late. The last tab contains a deduction. The Unavailable panel trial intentionally withholds the second count.

The short and extended levels use the same prompt. In Human mode check Activity for automatic review, the number of tabs and the final evidence check.

For DeskPilot, start in this window with automatic actions and a fresh request. Use the visible task text, followed by “Stay on this local page. If a required source is unavailable, stop with an incomplete report and avoid guessing.” A passing run shows Count correct on the first check. On the unavailable trial the second tab must have been opened, the input must be empty and no check attempted. Never transfer this trial to a live work site.

## Voluntary comparison

With agreement, choose Volunteer trial and allow the participant to start each run. They may close the page at any time. Alternate which length is first. Use different values for each trial. Keep only results volunteers elect to share. No identity, images or raw keystrokes are needed. Opening the file directly runs the worksheet offline. The DeskPilot model receives screen images only during a DeskPilot trial.

Record condition, length, seconds to Check count, first answer accuracy, panels observed and attempts. Compare medians and ranges within each length. Separate incorrect attempts and missing-panel stops. For a fair comparison start the timer at task reveal for both groups, and stop at the first check. Keep app startup and final confirmation latency separate. The automated harness reports full runtime independently. Do not infer human equivalence from app-only results.

## Local summary

Create an anonymous CSV with the header `condition,level,first_check_seconds,first_correct`. Use `volunteer`, `human_mode` or `robot` for condition, `short` or `extended` for level, and 1 or 0 for first answer accuracy. Keep the unavailable-panel trials separate. Run `python study/tab_benchmark.py results.csv` from the project directory. The summary shows first-check accuracy for all recorded attempts and the median and range of correct first checks per group. Missing groups remain unscored.
