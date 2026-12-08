# PagerView

A FLEX pager decoder for Windows (C# / WinForms) that drives RTL-SDR dongles directly.

- Decodes several FLEX channels at once from one dongle, with a waterfall and SDR#-style tuning.
- Favorites / ignore rules that work like PDW and read/write PDW's `filters.ini` format.
- Hides numeric, tone-only, damaged, unreadable and test/keep-alive pages if you want.

Personal project. See `build/BUILD.txt` for how the Windows build is published.
