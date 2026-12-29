# Checking reAL's winmm.dll against its source

Result for reAL 3.2.2 (commit `8830de5`) and 3.3.0 (commit `bbb73eb`), 28 and 29 December 2026: the rebuilt file and
the released one are both 27,648 bytes long, and all five sections (`.text`, `.rdata`, `.data`, `.rsrc`, `.reloc`) are
identical. Only two or three bytes from 0x80 on differ: they belong to the link time in the PE header.

| Release | SHA-256 | Link time (UTC) |
|---|---|---|
| 3.2.2 | `50f952f619cea37676ad308dd6afe830faeb650b0268aebf3e5cef673b1615f5` | 2026-12-27 21:00:17 |
| 3.3.0 | `0b0e9afe7cf5e3dd0e228fb84815daf3d8f2afbbb45f58c2f0c03a64d3844435` | 2026-12-28 15:45:14 |

The source of `winmm.dll` is the same in both versions; the files differ only in their version number and link time.
Microsoft Defender with the definitions 1.469.17.0 of 29 December 2026 reports neither of them.

What this shows: the released file was made from the published source. Whether that source is harmless is a separate
question. In a reading of `winmm/proxy.c` and `winmm/stubs.S` no network or registry access, no writing of files and no
access to other processes was found.

To repeat it, take [llvm-mingw](https://github.com/mstorsjo/llvm-mingw) 20261202 (**msvcrt** build, as reAL's README says):

```sh
git clone --branch 3.3.0 -c core.autocrlf=false https://github.com/PlayNeth/reAL && cd reAL
LLVM_MINGW=/path/to/llvm-mingw-20261202-msvcrt-<host> ./build.sh
```

Then compare `build/winmm.dll` with the file from the release, leaving out the four bytes of the time stamp. For the
results above, the commands `build.sh` uses for `winmm.dll` were run on their own.
