# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.39.0] - 2026-12-31
### Added
- the status bar shows if FSI is compiling or running the code, in different colors. Code with `#load`, or with a directive like `#r` between other code, is compiled and run in parts, and the status follows each part. For host apps the `Fsi.OnEmitting` event is raised now, when FSI starts to run the compiled code, and the new `Fsi.OnCompilingNextPart` event before each further part is compiled
- print timings to the log, off by default, turn them on with `printTimings=True` in the Settings.txt file: the startup of Fesh until the window is shown, until its first render and until FSI is ready (from the start of the process, or for the hosted editor from its creation), the time from showing the window to its first render, the creation of the FSI session on startup and on each reset, and each evaluation, split into compiling and running, also when it fails or is canceled. Each time comes with the number of garbage collections, like `#time "on"` in FSI
- the settings are reloaded when the Settings.txt file is changed in another editor. The theme, the font size, the line wrap of the log and the split and sizes of the editor and log change right away, the log lists the changed settings and those that need a restart, like `IndentationSize`
### Changed
- the hosting NuGet package for .NET Framework targets net48 instead of net472, so its version suffix is `-net48` instead of `-net472`. Hosts on .NET Framework 4.7.2 are not supported anymore
- the buttons of the search panel have icons in the style of the menu: a magnifier with an arrow down or up to find the next or previous match, and the Replace icon of the menu to replace the next match or, with a stack of boxes, all matches. They change color with the theme. Needs AvalonEditB `2.6.0`
- the standalone app and the hosting NuGet package for .NET 11 use FSharp.Compiler.Service `43.14.102` and FSharp.Core `11.0.102`
### Fixed
- the multiply operator in parentheses `(*)` is no longer highlighted as the start of a comment, e.g. in `List.reduce (*)`
- nested block comments like `(* a (* b *) c *)`, and block comments that contain `(*)`, are highlighted up to their real end. Brackets in the rest of such a comment are not colored or matched anymore
- the type checker runs again after a file is saved under a new path or renamed, so that errors from relative paths, e.g. in `#r` or `#load`, are shown or removed right away
- the type checker runs again when the Fesh window is activated and a file used via `#r` or `#load` was changed, created or deleted in the meantime, e.g. after editing a loaded script in another editor, or building a referenced dll that no script has run yet (FSI locks the dlls it has loaded until Fesh is closed)
- "Reset FSI" checks the current file again with the new type checker, before the errors of the previous one stayed until the next edit
- the package of an edited `#r "nuget: ..."` line is resolved when the cursor leaves the line, also when the version hints are turned off with `CheckNugetVersions=False`

## [0.38.0] - 2026-11-22
### Added
- the standalone app for .NET 10 and for .NET 8, installed with `Fesh.net10-dotnet10-Setup.exe` and `Fesh.net8-dotnet8-Setup.exe`. They stay on their .NET version and use F# 11 like the other versions. They install next to the other versions, in `%LOCALAPPDATA%\Fesh.net10` and `%LOCALAPPDATA%\Fesh.net8`, and keep their own settings in `%APPDATA%\Fesh.net10` and `%APPDATA%\Fesh.net8`
### Changed
- the update channels are named after what they follow: `dotnetLatest` for the latest .NET, now .NET 11, and `dotnetFramework` for .NET Framework 4.8. The latest .NET version moves to each new .NET version with its updates. Existing installs switch to the new channels with their next update. The installers are `Fesh-dotnetLatest-Setup.exe` and `Fesh.net48-dotnetFramework-Setup.exe` now

## [0.37.0] - 2026-11-14
### Added
- hosting NuGet package for .NET 11 and F# 11, with a `-net11` suffix
- icons in the completion list for the kind of each item, e.g. method, function, property, event, record field, type, union case, namespace, keyword, directive and NuGet package. Like in the menus, most of each icon is gray and one detail shows the family of the kind in color: purple for methods and functions, blue for properties, fields, values and union cases, amber for types and events, and red for exceptions. The names have the color the editor uses for their kind, from the `Semantic.` and keyword colors in SyntaxHighlightingFSharp.xshd. Keywords are italic like in the editor. In the light theme the selected item has a pale blue background instead of the dark blue one, so that its colors stay readable
- icons in the main menu and in the context menus of the editor, the log and the status bar. Most of each icon is in the text color, one detail shows the kind of command in color: green for evaluating in FSI, red for stop, close, delete and errors, blue for files and selections, amber for new, open, find and build, purple for view and folding, teal for text changes and olive for comments. The icons change color with the theme and fade when the menu item is disabled
### Changed
- the standalone app uses F# 11, with FSharp.Compiler.Service `43.13.101` and FSharp.Core `11.0.101`, for .NET Framework 4.8 and for .NET 11. The .NET version needs the .NET 11 Desktop Runtime and updates from the .NET 10 version
- the package without a suffix is for .NET 11 and F# 11 now. Hosts on .NET 10 should use the package with the `-net10` suffix
- Hide AutoOpen modules from editor completion lists with EditorBrowsable(EditorBrowsableState.Never).
- "Auto-Reload External Changes" in the File menu shows a checkbox, also when it is off, so that it looks like a setting and not like a command. The menu stays open when you click it, so that you see the checkbox change
- the group headers in the recent files list of the File menu, like "Yesterday", are dim labels aligned with the file names. The mouse doesn't highlight them and the arrow keys skip them

## [0.36.0] - 2026-10-17
### Added
- a `defines` field in `HostedStartUpData`, for conditional compilation symbols of the host app. They are passed as `--define:` arguments to FSI and to the type checker, so that `#if` blocks for the host are evaluated and checked.
- `FESH` is always defined for FSI and the type checker, and `FESHFX` too when running on .NET Framework, for `#if FESH` blocks in scripts.
- when an evaluation with `#r "nuget: ..."` lines fails and no .NET SDK is installed, the Log says that these lines need the .NET SDK and where to get it. Without the SDK the packages are not restored, and if there is no dotnet.exe at all, F# Interactive reports no error for these lines, only the names from the package are not defined. The SDK is looked for on startup and on each reset of FSI, on a background thread

## [0.35.0] - 2026-10-11
### Added
- a dark theme. Switch it with 'Toggle Dark / Light Theme' in the View menu. It switches right away, including the text already printed to the Log. The choice is saved as `DarkTheme` in the Settings.txt file.
- the dark colors of the syntax highlighting are in the SyntaxHighlightingFSharp.xshd file, as `darkForeground` attributes next to the light colors. They are based on the colors of F# in VS Code with its default dark theme and the Ionide extension, including the colors of nested brackets. All the distinctions of the light theme are kept, with shades of these colors
- mutable values and mutable record fields are underlined, in both themes. They have their own color, and so do the `mutable` keyword and the `<-` assignment
- a completion list for the package name in `#r "nuget: ..."` lines, with the previously used packages, the most used first. A package counts as used when it is picked from this list, and when code with its `#r "nuget: ..."` line is evaluated without errors. The counts are saved in the NuGet-Statistic.txt file in the Settings folder. From the third typed character on, the packages found on nuget.org are added to the list
- the control after a `#r "nuget: ..."` line also offers a newer prerelease, if there is one. For a prerelease version it offers a button to return to the latest stable version
- an animated spinner after a `#r "nuget: ..."` line, while the versions of its package are looked up for the first time
- the package name in a `#r "nuget: ..."` line gets the casing from its NuGet source, e.g. `fsharp.data` becomes `FSharp.Data`, as soon as its versions are looked up
- Go to Definition (F12, or right-click a name): selects where the name is defined, in the same file or in a file loaded with `#load`. For names from assemblies, like NuGet packages, it asks to open their source in VS Code. A source file on this computer opens with its git repository folder. Otherwise the source is found via SourceLink, or via the GitHub repository and commit in the .nuspec file of the package. Then either only the file is downloaded, or the repository is cloned with git at that commit, so that VS Code can load the project. From big repositories only the folder of the project is checked out. Both are cached in the Temp folder
### Changed
- the font of the tab headers is bigger. In the dark theme the tabs have rounded corners, and the selected tab curves into the editor below it, without the accent line on top. The border of the tabs continues around the editor
- the colored backgrounds of the error status and the FSI status in the status bar have rounded corners
- the colors of the code editor and of the Log window are in the SyntaxHighlightingFSharp.xshd file too, as `Editor.` and `Log.` colors, with `dark...` attributes for the dark theme. This includes the background, the foreground, the line number margin and the line numbers. The line number margin of the Log window has its own colors now. They are reloaded with the rest of the file, so all of them can be edited live with 'Open and watch SyntaxHighlighting in VS Code' in the About menu
- the colors of the semantic highlighting are in the SyntaxHighlightingFSharp.xshd file too, as `Semantic.` colors, so they can be edited and reloaded like the other syntax colors
- reloading the SyntaxHighlightingFSharp.xshd file after an edit updates all open tabs, not only the current one
- on .NET, cancelling a running script calls `System.Runtime.ControlledExecution` directly instead of changing private fields of FSharp.Compiler.Service via reflection. For this FSI always runs with `--exec`, it is added if it is missing in the FSI-Arguments.txt file
- highlighting the occurrences of the selected text in a long Log is faster. The Log text is no longer copied for each search, only new output is added, and new output is searched without a 50 ms delay
- 'Compile Script via MSBuild' finds MSBuild.exe via vswhere.exe, so it also finds Visual Studio 2026 and the Build Tools
- update AvalonLog to `0.21.0`, it brings AvalonEditB `2.5.0`
### Fixed
- in `p.X` only the record field `X` gets the color of record fields, not the `p.` before it
- typing a dot after a closing bracket, like in `System.Guid.NewGuid().` or `xs[0].`, opens the completion list with the members of that expression. Whitespace before the dot is skipped too, so it also works at the start of a correctly indented line, like in a method chain on several lines
- on .NET, cancelling a script that waits in a blocking call like `Thread.Sleep` no longer freezes the editor until that call returns
- a reset of FSI disposes the previous session. Before, every reset kept the previous session with its loaded references and its assembly resolve handler. If an evaluation of the previous session is still running, the session is disposed when that evaluation ends
- 'Open in VS Code', 'Open with VS Code' for file paths, and opening the SyntaxHighlightingFSharp.xshd file start VS Code via its `code.cmd` from the PATH. Before, Windows started `Code.exe` directly, hidden, and VS Code could ignore the file to open
- code that is edited while it is being evaluated is no longer marked as evaluated when the evaluation finishes
- in xml doc tooltips, inline tags like `<c>` outside of a `<summary>` tag are shown as code, not as a section header
- 'Compile Script' resolves the paths in `#r` and `#load` lines relative to the file that contains them, not to the current directory. It also handles the `#r` and `#load` lines in files that are loaded with `#load`
- 'Compile Script' sometimes did not print the `#r` line of the built dll and did not copy it to the clipboard, because the last build output arrived after the build process had ended

## [0.34.0] - 2026-10-05
### Added
- a small control after each `#r "nuget: ..."` line: a green check mark if the version is the latest, a button to update to the latest version, or a button to pin the latest version if none or a floating version like `1.*` is given, and a link icon to the project website if the package lists one. The versions come from the NuGet sources in the `NuGet.Config` files of the script folder, like for `dotnet restore`. Turn it off with `CheckNugetVersions=False` in the Settings.txt file.
### Changed
- add the NuGet.Protocol and NuGet.Versioning `7.9.0` packages as dependencies
### Fixed
- after editing a `#r "nuget: ..."` line the package is restored and type checked as soon as the caret leaves that line, not only after another line is edited

## [0.33.5] - 2026-10-04
### Added
- hosting NuGet package with a `-net10` suffix, alongside the existing .NET 10 package without a suffix
### Changed
- update FSharp.Compiler.Service to `43.12.401` and FSharp.Core to `10.1.401` for standalone, .NET 4.7.2 hosting and .NET 10 hosting; keep the compatible F# versions for .NET 8 and .NET 9 hosting
- update Velopack and its release packaging tool to `1.2.161`, SourceLink to `10.0.401`, and Ionide.KeepAChangelog.Tasks to `0.4.0`
- highlights of all occurrences of the selected text stay until Esc is pressed or other text is selected, the selected text itself never gets this highlight
- occurrences of the selected text are highlighted after 150 ms instead of 300 ms
### Fixed
- selecting text in the Log while the Editor had a selection (or the other way round) cleared the highlights it had just made
- clicking the status bar to step through the occurrences of the selected text stopped working after the first click
- 'Find next' in the search panel cleared the highlights of the selected text
- rare outdated highlights when the selection changed while its occurrences were still being searched
- restore highlighting of matching brackets at the cursor, with a light green background
- show the full FSharp.Core package version in the window title, including its patch number
- remove unused-value compiler warnings and NU1510 warnings about redundant package references on modern .NET targets
- fix solution builds failing because the hosting and standalone projects shared their NuGet restore assets and intermediate build files

## [0.33.2] - 2026-10-01
### Fixed
- when hosted: `#r` and `#load` not finding files next to the evaluated script by name or relative path, the folder of the script is now added via `#I` to FSI before its first evaluation. It stays included for all scripts until FSI is reset.
- `__SOURCE_DIRECTORY__` depending on the current directory, FSI now gets the full path of the script instead of just its name

## [0.33.1] - 2026-10-01
### Changed
- 'Reset FSI' asks before cancelling a running evaluation, the log is only cleared if the reset starts
- switching between sync and async FSI mode cancels the running evaluation (after confirmation)
- hosting API: new field `firstLine` on `EvalData`, new `Fsi.TryReset()` that returns if the reset was started
### Fixed
- 'Close and Delete File' deleting the file even when closing the tab was canceled
- 'Rename/Move' deleting the file when the name was kept or only its casing was changed
- file not being watched anymore after the "deleted or renamed" message, so a file that exists again was not noticed
- 'Save Incrementing' dropping the character before a single trailing digit, e.g. `test1.fsx` was saved as `tes2.fsx`
- possible endless loop in selection highlighting when the selection gets cleared while searching
- possible crash when the list of recently used files is accessed from several threads
- crash on Delete or Backspace in a rectangular selection on the first line
- crash on swapping the last word of a document to the right
- jump to the wrong line after a runtime error when only a part of the script was evaluated or when the error is in a file loaded via `#load`
- marking of evaluated code not being cleared on 'Reset FSI'
- closing the window shutting down the dispatcher of the UI thread instead of the one of the FSI thread
- tab shown as unsaved after saving a document that got tabs or LF line endings via paste
- font size of tooltips and completion window not using the saved size on startup
- event handlers of the scrollbar error markers piling up on every tab switch

## [0.33.0] - 2026-10-01
### Added
- `libFolders` field on `HostedStartUpData`: folders passed as `--lib:` to the type checker and FSI, to resolve `#r` references to host assemblies
- log a message when external file changes or a previously deleted file get reloaded
### Changed
- external file changes are detected faster
- separate reload prompt text for a file that was deleted and exists again
- hosting API: `CodeToEval` is split into `EvalRequest` and `EvalData` (the request plus the extracted code)
### Fixed
- repeated "file was changed, reload?" prompt on every focus when the document got tabs or LF line endings via paste
- file not being watched anymore for the rest of the session after answering 'No' in the reload prompt
- externally changed files being read while the other program is still writing them
- tab header not updating when a file gets deleted or restored
- bracket highlighting when a line ends right after a generic type parameter like `'T)`
- display of .NET and FSharp.Core version numbers, e.g. `9.0.300` was shown as `9.0.3`

## [0.32.3] - 2026-05-23
### Fixed
- when commenting code add a space after '//'

## [0.32.2] - 2026-05-10
### Added
- better highlight in xml doc comments
- highlight inline code between backticks or single quotes in xml doc tooltips
- command to reset FSI arguments to default values
### Changed
- silently reload externally changed files when the editor has no unsaved changes (configurable via `AutoReloadExternalChangesIfClean` setting)
- File menu: added "Auto-Reload External Changes" toggle to control the above

## [0.32.1] - 2026-05-10
### Fixed
- Fix release channel naming
- Fix coloring when numbers are in a identifier followed by a numeric literals suffix

## [0.32.0] - 2026-01-28
### Fixed
- Include netstandard.xml in output, to show better tooltips in net10

## [0.31.0] - 2025-12-19
### Fixed
- Show error line numbers for exceptions in hosted net8 context by using multiemit

## [0.30.1] - 2025-12-19
### Changed
- net472, net8, net9 nuget with suffix, net10 nuget without suffix
- don't load nuget packages while typing them to avoid loading unwanted packages

## [0.29.3] - 2025-12-15
### Changed
- Build NET core nuget targeting F# 8 and .Net 8 to try fix assembly load issues in Rhino and Revit

## [0.29.2] - 2025-12-14
### Fixed
- updating velopack channels

## [0.29.0] - 2025-12-14
### Changed
- support F# 10 and .Net 10
- fix bug in bracket highlighting

## [0.28.1] - 2025-10-04
### Fixed
- app expiry

## [0.28.0] - 2025-06-23
### Fixed
- in completions only add `()` to the end of a `unit -> unit` function name if it is at line start.

## [0.27.0] - 2025-05-25
### Added
- canRunAsync field to FeshHostSettings

## [0.26.3] - 2025-05-14
### Fixed
- fix net7 nuget build

## [0.26.2] - 2025-05-14
### Changed
- use latest F# 9.3

## [0.26.1] - 2025-04-20
### Changed
- publish net472 and net7 nuget separately due to build errors in Fesh.Rhino and Fesh.Revit

## [0.26.0] - 2025-04-16
### Added
- improve completion edge cases
- debounce selection highlighting

## [0.25.0] - 2025-03-19
### Fixed
- use AvalonLog 0.20.0 to fix Velopack missing method exception when hosting in Revit

## [0.24.1] - 2025-03-18
### Fixed
- use AvalonLog 0.19.0 to fix type load exception when hosting in Revit

## [0.24.0] - 2025-03-16
### Fixed
- allow completion for `_.`
- no completions on decimal period
- adjust cursor for  `#r ""` completion
- re-extend segment on completion when typing inside

## [0.23.0] - 2025-02-16
### Fixed
- include FSharp.Core.xml

## [0.22.0] - 2025-02-15
### Fixed
- Completions never replace next word too eagerly
### Changed
- keep the settings folder in local AppData, even when host is somewhere else
- don't install an update automatically if more than one instance of Fesh is running.

## [0.21.0] - 2025-01-20
### Fixed
- keep the settings folder in local AppData, even when host is somewhere else
- don't install an update automatically if more than one instance of Fesh is running.

## [0.20.0] - 2025-01-18
### Changed
- for portable version the location of SettingsFolder is inside the app folder now
- update to latest FSharp.Compiler.Service
- improved Readme and error messages

## [0.19.0] - 2025-01-12
### Changed
- create a Velopack installer
- enable auto updating via Velopack
- changed install Folder for Velopack to `.\AppData\Local\Fesh.net48\` for .Net 4.8
- changed Settings Folder to `.\AppData\Local\Fesh.Settings\` or `.\AppData\Local\Fesh.{host}.Settings\` if used via Nuget.
- line wrap off by default
### Added
- syntax highlighting for numeric suffixes

## [0.16.0] - 2024-12-14
### Added
- command for opening a file in VS Code
- command for closing and deleting a file
- command for renaming files
### Changed
- location of SettingsFolder
- simplify type signature of C# style optional args in tooltips

## [0.15.0] - 2024-11-22
### Added
- Support for F# 9.0

## [0.14.3] - 2024-11-10
### Added
- Release via Github Actions

## [0.14.2] - 2024-11-10
### Removed
- remove false warning about missing cancellation token

## [0.14.0] - 2024-11-03
### Added
- add FSI.Shutdown command for hosting

## [0.13.0] - 2024-10-20
### Fixed
- fix crash on assembly load conflict
- faster completion window
- optional tracking of evaluated code via settings

## [0.12.0] - 2024-10-13
### Added
- add check for updates on startup
- fix version number in Title
- enable cancellation of running code in net48 and net8

## [0.11.1] - 2024-10-06
### Fixed
- fix expiry date

## [0.11.0] - 2024-10-06
### Fixed
- fix VisualLine not collapsed crash

## [0.10.0] - 2024-08-25
### Added
- enable DefaultCode in host settings

## [0.9.0] - 2024-07-05
### Added
- first public release

[Unreleased]: https://github.com/goswinr/Fesh/compare/0.39.0...HEAD
[0.39.0]: https://github.com/goswinr/Fesh/compare/0.38.0...0.39.0
[0.38.0]: https://github.com/goswinr/Fesh/compare/0.37.0...0.38.0
[0.37.0]: https://github.com/goswinr/Fesh/compare/0.36.0...0.37.0
[0.36.0]: https://github.com/goswinr/Fesh/compare/0.35.0...0.36.0
[0.35.0]: https://github.com/goswinr/Fesh/compare/0.34.0...0.35.0
[0.34.0]: https://github.com/goswinr/Fesh/compare/0.33.5...0.34.0
[0.33.5]: https://github.com/goswinr/Fesh/compare/0.33.2...0.33.5
[0.33.2]: https://github.com/goswinr/Fesh/compare/0.33.1...0.33.2
[0.33.1]: https://github.com/goswinr/Fesh/compare/0.33.0...0.33.1
[0.33.0]: https://github.com/goswinr/Fesh/compare/0.32.3...0.33.0
[0.32.3]: https://github.com/goswinr/Fesh/compare/0.32.2...0.32.3
[0.32.2]: https://github.com/goswinr/Fesh/compare/0.32.1...0.32.2
[0.32.1]: https://github.com/goswinr/Fesh/compare/0.32.0...0.32.1
[0.32.0]: https://github.com/goswinr/Fesh/compare/0.31.0...0.32.0
[0.31.0]: https://github.com/goswinr/Fesh/compare/0.30.1...0.31.0
[0.30.1]: https://github.com/goswinr/Fesh/compare/0.29.3...0.30.1
[0.29.3]: https://github.com/goswinr/Fesh/compare/0.29.2...0.29.3
[0.29.2]: https://github.com/goswinr/Fesh/compare/0.29.0...0.29.2
[0.29.0]: https://github.com/goswinr/Fesh/compare/0.28.1...0.29.0
[0.28.1]: https://github.com/goswinr/Fesh/compare/0.28.0...0.28.1
[0.28.0]: https://github.com/goswinr/Fesh/compare/0.27.0...0.28.0
[0.27.0]: https://github.com/goswinr/Fesh/compare/0.26.3...0.27.0
[0.26.3]: https://github.com/goswinr/Fesh/compare/0.26.2...0.26.3
[0.26.2]: https://github.com/goswinr/Fesh/compare/0.26.1...0.26.2
[0.26.1]: https://github.com/goswinr/Fesh/compare/0.26.0...0.26.1
[0.26.0]: https://github.com/goswinr/Fesh/compare/0.25.0...0.26.0
[0.25.0]: https://github.com/goswinr/Fesh/compare/0.24.1...0.25.0
[0.24.1]: https://github.com/goswinr/Fesh/compare/0.24.0...0.24.1
[0.24.0]: https://github.com/goswinr/Fesh/compare/0.23.0...0.24.0
[0.23.0]: https://github.com/goswinr/Fesh/compare/0.22.0...0.23.0
[0.22.0]: https://github.com/goswinr/Fesh/compare/0.21.0...0.22.0
[0.21.0]: https://github.com/goswinr/Fesh/compare/0.20.0...0.21.0
[0.20.0]: https://github.com/goswinr/Fesh/compare/0.19.0...0.20.0
[0.19.0]: https://github.com/goswinr/Fesh/compare/0.16.0...0.19.0
[0.16.0]: https://github.com/goswinr/Fesh/compare/0.15.0...0.16.0
[0.15.0]: https://github.com/goswinr/Fesh/compare/0.14.3...0.15.0
[0.14.3]: https://github.com/goswinr/Fesh/compare/0.14.2...0.14.3
[0.14.2]: https://github.com/goswinr/Fesh/compare/0.14.0...0.14.2
[0.14.0]: https://github.com/goswinr/Fesh/compare/0.13.0...0.14.0
[0.13.0]: https://github.com/goswinr/Fesh/compare/0.12.0...0.13.0
[0.12.0]: https://github.com/goswinr/Fesh/compare/0.11.1...0.12.0
[0.11.1]: https://github.com/goswinr/Fesh/compare/0.11.0...0.11.1
[0.11.0]: https://github.com/goswinr/Fesh/compare/0.10.0...0.11.0
<!-- [0.10.0]: https://github.com/goswinr/Fesh/compare/0.9.0...0.10.0
[0.9.0]: https://github.com/goswinr/Fesh/releases/tag/0.9.0 -->


