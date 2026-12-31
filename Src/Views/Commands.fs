namespace Fesh.Views

open System
open System.Windows.Documents
open System.Diagnostics
open System.Windows.Input

open AvalonEditB
open AvalonEditB.Editing

open Fittings.Command

open Fesh
open Fesh.Util
open Fesh.Model
open Fesh.Editor
open Fesh.Editor.SelectionForEval


/// A small dialog with a question, details, a button for each choice and a Cancel button
module ChoiceDialog =
    open Fittings // for TextBlockSelectable

    /// Returns the index of the chosen button, or None for Cancel or closing the window
    let show (owner:Windows.Window, title:string, question:string, details:string, choices:list<string>) : option<int> =
        let chosen = ref None
        let w =
            Windows.Window(
                Title = title,
                Owner = owner,
                SizeToContent = Windows.SizeToContent.WidthAndHeight,
                ResizeMode = Windows.ResizeMode.NoResize,
                WindowStartupLocation = Windows.WindowStartupLocation.CenterOwner,
                ShowInTaskbar = false)
        ThemeChrome.registerWindow w null Theme.darkChrome.popup
        let text (t:string) =
            TextBlockSelectable(Text = t, TextWrapping = Windows.TextWrapping.Wrap, MaxWidth = 640.0, Margin = Windows.Thickness(0.0, 0.0, 0.0, 10.0))
        let panel = Windows.Controls.StackPanel(Margin = Windows.Thickness 16.0)
        let q = text question
        q.FontWeight <- Windows.FontWeights.Bold
        panel.Children.Add q |> ignore
        panel.Children.Add (text details) |> ignore
        let buttons =
            Windows.Controls.StackPanel(
                Orientation = Windows.Controls.Orientation.Horizontal,
                HorizontalAlignment = Windows.HorizontalAlignment.Right,
                Margin = Windows.Thickness(0.0, 6.0, 0.0, 0.0))
        let addButton (label:string) (choice:option<int>) =
            let b =
                Windows.Controls.Button(
                    Content = label,
                    MinWidth = 90.0,
                    Padding = Windows.Thickness(10.0, 3.0, 10.0, 3.0),
                    Margin = Windows.Thickness(8.0, 0.0, 0.0, 0.0),
                    IsDefault = (choice = Some 0),
                    IsCancel = choice.IsNone)
            b.Click.Add(fun _ -> chosen.Value <- choice; w.Close())
            buttons.Children.Add b |> ignore
        choices |> List.iteri (fun i c -> addButton c (Some i))
        addButton "Cancel" None
        panel.Children.Add buttons |> ignore
        w.Content <- panel
        w.ShowDialog() |> ignore
        chosen.Value


type Commands (grid:TabsAndLog, statusBar:FeshStatusBar)  =

    let fonts  = Fonts(grid)
    let tabs   = grid.Tabs
    let log    = grid.Log
    let config = grid.Config
    let fsi    = tabs.Fsi

    let curr()   = tabs.Current.Editor

    let fName()  = tabs.Current.Editor.FilePath.FileName

    let markEvaluated()        =  curr().DrawingServices.evalTracker.MarkEvaluatedTillLineRedraw(Selection.currentLineIdx tabs.CurrAvaEdit  ) // F2
    let evalTillCurLine()      =  fsi.Evaluate {editor=curr(); amount = FsiSegment <|Selection.linesTillCursor(tabs.CurrAvaEdit)   ; logger=None; scriptName=fName()} //F3
    let evalContinue()         =  fsi.Evaluate {editor=curr(); amount=ContinueFromChanges; logger=None; scriptName=fName()} // F4 //(if curr().FilePath.ExistsAsFile then tabs.SaveAsync(tabs.Current));
    let evalAllText()          =                                             fsi.Evaluate {editor=curr(); amount=All; logger=None; scriptName=fName()} //F5
    let evalAllTextSave()      =               tabs.SaveAsync(tabs.Current); fsi.Evaluate {editor=curr(); amount=All; logger=None; scriptName=fName()} // F6
    let evalAllTextSaveClear() =  log.Clear(); tabs.SaveAsync(tabs.Current); fsi.Evaluate {editor=curr(); amount=All; logger=None; scriptName=fName()} // F7

    let evalSelectedLines()    =  fsi.Evaluate {editor=curr(); amount = FsiSegment <|SelectionForEval.expandSelectionToFullLines(tabs.CurrAvaEdit) ; logger=None; scriptName=fName()}
    let evalSelectedText()     =  fsi.Evaluate {editor=curr(); amount = FsiSegment <|SelectionForEval.current (tabs.CurrAvaEdit)                   ; logger=None; scriptName=fName()}   // null or empty check is done in fsi.Evaluate

    let toggleTheme() =
        let dark = not Theme.isDark
        Theme.set dark
        config.Settings.SetBool (Theme.SettingsStr, dark) |> ignore
        config.Settings.SaveWithDelay ()

    let goToError()            =  ErrorUtil.getNextSegment(curr()) |> Option.iter (fun s -> curr().Folds.GoToOffsetAndUnfold(s.Offset, s.Length, false))

    /// Set by reset(), to check the current file with the new type checker, but only once the new FSI session is ready:
    /// its creation runs in the same process, and in a host app it changes the current directory for a moment.
    let mutable recheckWhenReady = false
    do
        fsi.OnIsReady.Add(fun () ->
            if recheckWhenReady then
                recheckWhenReady <- false
                tabs.RecheckCurrent())

    let reset() =
        if fsi.TryReset() then // TryReset asks before cancelling a running evaluation
            log.Clear()
            Checker.Reset()
            recheckWhenReady <- true // the ready event is raised later, on this UI thread

    /// Selects the range in the editor and unfolds it if needed
    let selectRange (ed:Editor, r:FSharp.Compiler.Text.Range) =
        let doc = ed.AvaEdit.Document
        if r.StartLine <= doc.LineCount then // the document might have become shorter since it was type checked
            let ln  = doc.GetLineByNumber r.StartLine
            let st  = ln.Offset + min r.StartColumn ln.Length
            let len = if r.EndLine = r.StartLine then min (r.EndColumn - r.StartColumn) (ln.EndOffset - st) else 0
            ed.Folds.GoToOffsetAndUnfold(st, max 0 len, true)

    /// Asks before downloading anything or opening VS Code.
    /// Returns the index of the chosen button, or None for Cancel.
    let ask (question:string, details:string, choices:list<string>) =
        ChoiceDialog.show(grid.FeshWindow.Window, "Fesh | Go to Definition", question, details, choices)

    let logNoSource (d:Definition, asm:string, dll:option<string>, builtFrom:option<FSharp.Compiler.Text.Range>, reason:string) =
        IFeshLog.log.PrintfnInfoMsg "Go to Definition: no source found for '%s' from the assembly %s, because %s." d.fullName asm reason
        dll       |> Option.iter (fun p -> IFeshLog.log.PrintfnInfoMsg "    assembly: %s" p)
        builtFrom |> Option.iter (fun r -> IFeshLog.log.PrintfnInfoMsg "    compiled from: %s  Line:%d" r.FileName r.StartLine)

    let openSourceLinkFile (src:SourceLinkFile) =
        async {
            do! SourceLink.downloadSource src
            VSCode.openAt(None, src.localPath, SourceLink.declarationLine src, 1)
        }

    /// Clones the repository and opens its folder in VS Code, so that VS Code can load the project.
    let openRepository (src:SourceLinkFile) =
        async {
            match GitClone.tryGitHubFile src.url with
            | None ->
                IFeshLog.log.PrintfnInfoMsg "The source is not on GitHub, so only the file is opened: %s" src.url
                do! openSourceLinkFile src
            | Some g ->
                let! dir = GitClone.clone g
                let file = GitClone.fileInClone g
                if IO.File.Exists file then
                    VSCode.openAt(Some dir, file, SourceLink.declarationLine { src with localPath = file }, 1)
                else
                    IFeshLog.log.PrintfnIOErrorMsg "The file %s is not in the clone in %s" g.path dir
        }

    let openFileText (src:SourceLinkFile) =
        if IO.File.Exists src.localPath then $"Open File: opens the file that was downloaded before from\r\n{src.url}"
        else                                 $"Open File: downloads only the file\r\n{src.url}"

    let openRepositoryText (g:option<GitHubFile>) =
        let why = "with git, so that VS Code can load the project and navigate further. From big repositories only the folder of the project."
        match g with
        | Some g when GitClone.isCloned g -> $"Open Repository: opens the clone from before in\r\n{GitClone.folder g}"
        | Some g -> $"Open Repository: clones github.com/{g.owner}/{g.repo} at the commit of the build {why}"
        | None   -> $"Open Repository: clones the repository at the commit of the build {why}"

    let goToDefinition (d:Definition) =
        match d.location with
        | InThisFile r ->
            selectRange(curr(), r)

        | InLoadedFile (fi, r) ->
            if tabs.AddFile(fi, true) then
                let ed = curr()
                // A tab that was just opened is not laid out yet, ScrollTo would have no effect. So wait for the layout:
                ed.AvaEdit.Dispatcher.BeginInvoke(Windows.Threading.DispatcherPriority.Background, Action(fun () ->
                    selectRange(ed, r)
                    ed.AvaEdit.TextArea.Focus() |> ignore
                    )) |> ignore

        | InLibrarySource (fi, r) -> // Fesh can't load projects, so VS Code is better for navigating further from there
            let folder = VSCode.projectFolder fi
            if Option.isSome (ask ($"Open the source of '{d.name}' in VS Code?", $"File: {fi.FullName}\r\nLine: {r.StartLine}\r\nFolder: {folder}", ["Open in VS Code"])) then
                VSCode.openAt(Some folder, fi.FullName, r.StartLine, r.StartColumn + 1)

        | InAssembly (asm, None, builtFrom) ->
            logNoSource(d, asm, None, builtFrom, "the assembly file is unknown")

        | InAssembly (asm, Some dll, builtFrom) ->
            let failed reason = logNoSource(d, asm, Some dll, builtFrom, reason)
            let startDownload (work:Async<unit>) =
                async {
                    try do! work
                    with e -> failed (SourceLink.errorMessage e)
                } |> Async.Start
            let question = $"Open the source of '{d.name}' in VS Code?"
            match SourceLink.lookup(d.symbol, dll, builtFrom) with
            | NoSource reason ->
                failed reason
            | SourceFound src ->
                match GitClone.tryGitHubFile src.url with
                | None ->
                    if Option.isSome (ask (question, openFileText src, ["Open File"])) then
                        startDownload (openSourceLinkFile src)
                | Some g ->
                    match ask (question, openFileText src + "\r\n\r\n" + openRepositoryText (Some g), ["Open File"; "Open Repository"]) with
                    | Some 0 -> startDownload (openSourceLinkFile src)
                    | Some _ -> startDownload (openRepository src)
                    | None   -> ()
            | SymbolsNeeded pdb ->
                let details =
                    $"The URL of the source is in the debug symbols of {asm}. Fesh downloads them first, from symbols.nuget.org or msdl.microsoft.com:\r\n{pdb.pdbName}"
                    + "\r\n\r\nOpen File: then downloads only the file."
                    + "\r\n\r\n" + openRepositoryText None
                match ask (question, details, ["Open File"; "Open Repository"]) with
                | None -> ()
                | Some choice ->
                    startDownload (async {
                        match! SourceLink.downloadSymbols(d.symbol, dll, builtFrom, pdb) with
                        | SourceFound src -> if choice = 0 then do! openSourceLinkFile src else do! openRepository src
                        | SymbolsNeeded _ -> failed "its downloaded debug symbols could not be read"
                        | NoSource reason -> failed reason
                        })

    let goToDefinitionAtCaret() =
        let ed = curr()
        match GoToDefinition.find(ed, ed.AvaEdit.CaretOffset) with
        | Some d -> goToDefinition d
        | None ->
            match ed.FileCheckState with
            | Done _ -> IFeshLog.log.PrintfnInfoMsg "Go to Definition: there is no symbol at the caret."
            | _      -> IFeshLog.log.PrintfnInfoMsg "Go to Definition: the type check is not done yet. Try again in a moment."

    let resetFsiArgs() =
        let previous, defaults = config.FsiArguments.ResetToDefault()
        let printArgs (args:string[]) =
            for a in args do IFeshLog.log.PrintfnInfoMsg "    %s" a
        IFeshLog.log.PrintfnInfoMsg "FSI arguments reset to defaults."
        IFeshLog.log.PrintfnInfoMsg "Previous arguments:"
        printArgs previous
        IFeshLog.log.PrintfnInfoMsg "New (default) arguments:"
        printArgs defaults
        IFeshLog.log.PrintfnInfoMsg "Reset FSI (Ctrl + Alt + R) to apply the new arguments."
        IFeshLog.log.PrintfnInfoMsg $"FSI arguments are saved in: {config.RunContext.SettingsFileInfo.DirectoryName}/FSI-Arguments.txt "
        IFeshLog.log.PrintfnInfoMsg "You can edit FSI arguments in that file and restart FSI to apply the changes."


    //let evalFromCursor()       =  let ln,tx = Selection.linesFromCursor(tabs.CurrAvaEdit)             in  fsi.Evaluate {editor=curr(); code = tx ; file=curr().FilePath; allOfFile=false; fromLine = ln }

    let compileScr(useMsBuild) = CompileScript.compileScript(tabs.CurrAvaEdit.Text, curr().FilePath,  useMsBuild, grid.Config)

    //let version = lazy (let an = Reflection.Assembly.GetAssembly(tabs.GetType()).GetName() in sprintf "%s %s" an.Name (an.Version.ToString()))

    //see https://github.com/icsharpcode/AvalonEdit/blob/697ff0d38c95c9e5a536fbc05ae2307ec9ef2a63/AvalonEditB/Editing/CaretNavigationCommandHandler.cs#L73
    //TODO these get evaluated for each cmd on every mouse click or key press. is this OK?  any lag ?? in Can-execute for commands

    let isEse (_:obj) = tabs.Current.Editor.AvaEdit.SelectionLength > 0 // Editor
    let isLse (_:obj) = log.AvalonLog.Selection.Length > 0 // Log
    let isAsy (_:obj) = (fsi.State = Evaluating || fsi.State = Compiling) && fsi.Mode.IsAsync


    // NOTE :--------------------------------------------------------------------
    // some more gestures and for selection manipulation are defined in module CursorBehavior.previewKeyDown(..)
    // NOTE :--------------------------------------------------------------------

    // File menu:
    member val NewTab            = {name= "New File"                  ;gesture= "Ctrl + N"       ;icon= MenuIcon.NewFile          ;cmd= mkCmdSimple (fun _ -> tabs.AddTab(new Tab(Editor.New(config)),true))    ;tip="Creates a new script file."   }
    member val OpenFile          = {name= "Open File"                 ;gesture= "Ctrl + O"       ;icon= MenuIcon.OpenFile         ;cmd= mkCmdSimple (fun _ -> tabs.OpenFile())                                 ;tip="Opens a script file."  }
    member val OpenInVSCode      = {name= "Open in VS Code"           ;gesture= "Ctrl + Shift + O" ;icon= MenuIcon.OpenExternal     ;cmd= mkCmdSimple (fun _ -> tabs.OpenInVSCode())                           ;tip="Saves changes and opens the current script file in VS Code. You can change the file there. Fesh wil prompt you to load changes back."  }
    member val OpenTemplateFile  = {name= "Edit Template File"        ;gesture= ""               ;icon= MenuIcon.EditTemplate     ;cmd= mkCmdSimple (fun _ -> tabs.AddFile(config.DefaultCode.FileInfo,true)|> ignore)     ;tip="Opens the template file that is used when creating a New File ( Ctrl + N)." }
    member val Save              = {name= "Save"                      ;gesture= "Ctrl + S"       ;icon= MenuIcon.Save             ;cmd= mkCmdSimple (fun _ -> tabs.Save(tabs.Current) |> ignore )              ;tip="Saves the file. Shows a dialog only if the open file does not exist anymore." }
    member val Rename            = {name= "Rename/Move"               ;gesture= ""               ;icon= MenuIcon.Rename           ;cmd= mkCmdSimple (fun _ -> tabs.Rename(tabs.Current) |> ignore)             ;tip="Shows a dialog to Rename and/or Move the file." }
    member val Export            = {name= "Duplicate/Export"          ;gesture= ""               ;icon= MenuIcon.Export           ;cmd= mkCmdSimple (fun _ -> tabs.Export(tabs.Current) |> ignore)             ;tip="Shows a dialog to duplicate the file at a new path or name. But keeps the file open at previous location." }
    member val SaveAs            = {name= "Save As"                   ;gesture= "Ctrl + Alt + S" ;icon= MenuIcon.SaveAs           ;cmd= mkCmdSimple (fun _ -> tabs.SaveAs(tabs.Current) |> ignore)             ;tip="Shows a dialog to save the file at a new path or name.(Keeping the old file at the current name and location.)" }
    member val SaveIncrementing  = {name= "Save Incrementing"         ;gesture= ""               ;icon= MenuIcon.SaveIncrementing ;cmd= mkCmdSimple (fun _ -> tabs.SaveIncremental(tabs.Current) |> ignore)    ;tip="Saves with increased last character of filename.\r\nCan be alphabetic or numeric ( e.g.  d->e or 5->6).\r\nDoes not overwrite any existing file."}
    member val SaveAll           = {name= "Save All"                  ;gesture= "Ctrl + Shift + S";icon= MenuIcon.SaveAll          ;cmd=mkCmdSimple (fun _ -> for t in tabs.AllTabs do tabs.Save(t) |> ignore) ;tip="Saves all tabs. Shows a dialog only if the open file does not exist on disk." }
    member val Close             = {name= "Close File"                ;gesture= "Ctrl + F4"      ;icon= MenuIcon.Close            ;cmd= mkCmdSimple (fun _ -> tabs.CloseTab(tabs.Current))                     ;tip="Closes the current tab, if there is only one tab then the default tab will be shown."}
    member val CloseDelete       = {name= "Close and Delete File"     ;gesture= ""               ;icon= MenuIcon.Delete           ;cmd= mkCmdSimple (fun _ -> tabs.CloseDelete(tabs.Current))                  ;tip="Closes the current tab and deletes the file to the recycle bin, if there is only one tab then the default tab will be shown."}
    member val SaveLog           = {name= "Save Text in Log"          ;gesture= ""               ;icon= MenuIcon.SaveLog          ;cmd= mkCmdSimple (fun _ -> log.SaveAllText(curr().FilePath))                ;tip="Saves all text from Log Window." }
    member val SaveLogSel        = {name= "Save Selected Text in Log" ;gesture= ""               ;icon= MenuIcon.SaveLogSelection ;cmd= mkCmd isLse (fun _ -> log.SaveSelectedText(curr().FilePath))           ;tip="Saves selected text from Log Window."  }

    // Edit menu:
    member val Comment           = {name= "Comment"                   ;gesture= "Ctrl + K"       ;icon= MenuIcon.Comment       ;cmd = mkCmdSimple (fun _ -> Commenting.comment tabs.CurrAvaEdit)             ;tip="Removes '//' at the beginning of current line, \r\nor from all line touched by current selection" }
    member val UnComment         = {name= "Uncomment"                 ;gesture= "Ctrl + U"       ;icon= MenuIcon.Uncomment     ;cmd = mkCmdSimple (fun _ -> Commenting.unComment tabs.CurrAvaEdit)           ;tip="Puts '//' at the beginning of current line, \r\nor all line touched by current selection" }
    member val ToggleComment     = {name= "Toggle Comment"            ;gesture= "Ctrl + /"       ;icon= MenuIcon.ToggleComment ;cmd = mkCmdSimple (fun _ -> Commenting.toggleComment tabs.CurrAvaEdit)       ;tip="Toggles the commented lines in current selection." }
    member val SwapLineUp        = {name= "Swap Lines Up"             ;gesture= "Alt + Up"       ;icon= MenuIcon.SwapLineUp    ;cmd = mkCmdSimple (fun _ -> SwapLines.swapLinesUp  (curr()))     ;tip="Swaps the current line(s) with the previous line."  }
    member val SwapLineDown      = {name= "Swap Lines Down"           ;gesture= "Alt + Down"     ;icon= MenuIcon.SwapLineDown  ;cmd = mkCmdSimple (fun _ -> SwapLines.swapLinesDown(curr()))     ;tip="Swaps the current line(s) with the next line."  }
    member val ToggleBoolean     = {name= "Toggle bool literal"       ;gesture= "Ctrl + T"       ;icon= MenuIcon.ToggleBool    ;cmd = mkCmdSimple (fun _ -> CursorBehavior.toggleBoolean(tabs.CurrAvaEdit) );tip="Converts a 'true' literal to 'false' and a 'false' literal to 'true' if they are currently selected exclusively." }
    member val AlignCode         = {name= "Align Code Vertically"     ;gesture= "Ctrl + I"       ;icon= MenuIcon.AlignCode     ;cmd = mkCmdSimple (fun _ -> AlignText.alignByNonLetters(curr()))  ;tip="Experimental Feature, Tries to inserts spaces where required so that non-letter symbols align vertically." }

    // Select menu:
    member val SelectLine        = {name= "Select Current Line"       ;gesture= "Ctrl  + L"     ;icon= MenuIcon.SelectLine     ;cmd= mkCmdSimple (fun _ -> expandSelectionToFullLines(tabs.CurrAvaEdit) |> ignore )  ;tip="Selects the current line"} // TODO compare VSCODE shortcuts to  see https://github.com/icsharpcode/SharpDevelop/wiki/Keyboard-Shortcuts
    member val SwapWordLeft      = {name= "Swap selected word left"   ;gesture= "Alt + Left"    ;icon= MenuIcon.SwapWordLeft   ;cmd= mkCmdSimple (fun _ -> SwapWords.left  tabs.CurrAvaEdit|> ignore )  ;tip="Swaps the currently selected word with the word on the left. A word may include any letter, digit, underscore or dot."}
    member val SwapWordRight     = {name= "Swap selected word right"  ;gesture= "Alt + Right"   ;icon= MenuIcon.SwapWordRight  ;cmd= mkCmdSimple (fun _ -> SwapWords.right tabs.CurrAvaEdit|> ignore )  ;tip="Swaps the currently selected word with the word on the right. A word may include any letter, digit, underscore or dot."}
    member val GoToDefinition    = {name= "Go to Definition"          ;gesture= "F12"           ;icon= MenuIcon.GoToDefinition ;cmd= mkCmdSimple (fun _ -> goToDefinitionAtCaret())  ;tip="Jumps to where the symbol at the caret is defined, in this file or in a file loaded with #load.\r\nFor symbols from assemblies, like NuGet packages, it asks to open their source in VS Code.\r\nIf the source is not on this computer, it is downloaded via SourceLink."}

    // FSI menu:
    member val MarkEval          = {name= "Mark as Evaluated till Current Line" ;gesture= "F2"             ;icon= MenuIcon.MarkEvaluated        ;cmd= mkCmdSimple (fun _ -> markEvaluated())        ;tip="Marks text till current line inclusive as evaluated." }
    member val RunTextTillCursor = {name= "Evaluate till Current Line"          ;gesture= "F3"             ;icon= MenuIcon.EvaluateTillLine     ;cmd= mkCmdSimple (fun _ -> evalTillCurLine())       ;tip="Sends all lines till and including the current line to FSharp Interactive." }
    member val EvalContinue      = {name= "Continue Evaluation"                 ;gesture= "F4"             ;icon= MenuIcon.ContinueEvaluation   ;cmd= mkCmdSimple (fun _ -> evalContinue())         ;tip="Sends all changed or new lines after the end of the gray background text to FSharp Interactive." }
    member val RunAllText        = {name= "Evaluate All"                        ;gesture= "F5"             ;icon= MenuIcon.EvaluateAll          ;cmd= mkCmdSimple (fun _ -> evalAllText() )         ;tip="Sends all text in the current file to FSharp Interactive." }
    member val RunAllTextSave    = {name= "Save, Evaluate All"                  ;gesture= "F6"             ;icon= MenuIcon.SaveEvaluateAll      ;cmd= mkCmdSimple (fun _ -> evalAllTextSave())      ;tip="First saves the current file, then sends all it's text to FSharp Interactive." }
    member val RunAllTxSaveClear = {name= "Clear Log, Save, Evaluate All"       ;gesture= "F7"             ;icon= MenuIcon.ClearSaveEvaluateAll ;cmd= mkCmdSimple (fun _ -> evalAllTextSaveClear()) ;tip="First clears the Log window, then saves current file, then sends all text to FSharp Interactive,." }
    member val RunCurrentLines   = {name= "Evaluate Current Lines"               ;gesture= "Ctrl + Enter"   ;icon= MenuIcon.EvaluateLines        ;cmd= mkCmdSimple (fun _ -> evalSelectedLines())    ;tip="Sends the currently selected lines in the editor to FSharp Interactive.\r\nIncludes partially selected lines in full."}
    member val RunSelectedText   = {name= "Evaluate Selected Text"              ;gesture= "Alt + Enter"    ;icon= MenuIcon.EvaluateSelection    ;cmd= mkCmd isEse (fun _ -> evalSelectedText())     ;tip="Sends the currently selected text in the editor to FSharp Interactive." }// TODO mark evaluated code with gray background


    member val GoToError         = {name= "Scroll to Errors"              ;gesture= "Ctrl + E"        ;icon= MenuIcon.GoToError      ;cmd= mkCmdSimple (fun _ -> goToError())             ;tip="Scrolls step by step through error segments. Unfold if needed." }
    member val ClearLog          = {name= "Clear Log"                     ;gesture= "Ctrl + Alt + C"  ;icon= MenuIcon.ClearLog       ;cmd= mkCmdSimple (fun _ -> log.Clear())             ;tip="Clears all text from FSI Log window."  }
    member val CancelFSI         = {name= "Cancel FSI"                    ;gesture= "Ctrl + Break"    ;icon= MenuIcon.Cancel         ;cmd= mkCmd isAsy (fun _ -> fsi.CancelIfAsync())     ;tip="Cancels running FSI evaluation. Via " + if config.RunContext.IsRunningOnDotNetCore then "System.Runtime.ControlledExecution." else "Thread.Abort()" }
    member val ResetFSI          = {name= "Reset FSI"                     ;gesture= "Ctrl + Alt + R"  ;icon= MenuIcon.Reset          ;cmd= mkCmdSimple (fun _ -> reset())                 ;tip="Clears all text from FSI Log window and reset FSharp Interactive and FSharp type checker." }
    member val ResetFsiArgs      = {name= "Reset FSI Arguments to Default";gesture= ""                ;icon= MenuIcon.ResetArguments ;cmd= mkCmdSimple (fun _ -> resetFsiArgs())          ;tip="Overwrites FSI-Arguments.txt with the built-in defaults and prints previous and new arguments to the log window.\r\nReset FSI to apply the new arguments." }
    member val ToggleSync        = {name= "Toggle Sync / Async"           ;gesture= ""                ;icon= MenuIcon.ToggleSync     ;cmd= mkCmdSimple (fun _ -> fsi.ToggleSync())        ;tip="Switches between synchronous and asynchronous evaluation in FSI, see status in StatusBar."}
    member val CompileScriptSDK  = {name= "Compile Script via dotnet SDK" ;gesture= "Ctrl + Alt + B"  ;icon= MenuIcon.CompileSdk     ;cmd= mkCmdSimple (fun _ -> compileScr(false))       ;tip="Creates an fsproj from the template file in settings folder with current code (including unsaved changes) and tries to build it via 'dotnet build'.\r\nAll code must be in modules or behind an `#if INTERACTIVE directive`.\r\nThe dotnet SDK needs to be installed.\r\n See log window for output."}
    member val CompileScriptMSB  = {name= "Compile Script via MSBuild"    ;gesture= "Ctrl + Shift + B";icon= MenuIcon.CompileMSBuild ;cmd= mkCmdSimple (fun _ -> compileScr(true))        ;tip="Creates an fsproj from the template file in settings folder with current code (including unsaved changes) and tries to build it via MSBuild.\r\nAll code must be in modules or behind an `#if INTERACTIVE directive`.\r\n MSBuild or VisualStudio needs to be installed.\r\n See log window for output."}

    // View menu:
    member val ToggleSplit       = {name= "Toggle Window Split"           ;gesture= ""            ;icon= MenuIcon.ToggleSplit ;cmd= mkCmdSimple (fun _ -> grid.ToggleSplit())         ;tip="Toggles between vertical and horizontal window arrangement of Editor and Log View." }
    member val ToggleLogSize     = {name= "Toggle Log Maximized"          ;gesture= "F11"         ;icon= MenuIcon.MaximizeLog ;cmd= mkCmdSimple (fun _ -> grid.ToggleMaxLog())        ;tip="Maximizes or resets the size of the Log window. \r\n(depending on current state)" }
    member val ToggleLogLineWrap = {name= "Toggle Line Wrapping in Log"   ;gesture= "Alt + Z"     ;icon= MenuIcon.LineWrap    ;cmd= mkCmdSimple (fun _ -> log.ToggleLineWrap(config)) ;tip="Toggles the Line Wrapping on or off for the Log window" }
    member val FontBigger        = {name= "Make Font Bigger"              ;gesture= "Ctrl + '+'"  ;icon= MenuIcon.FontBigger  ;cmd= mkCmdSimple (fun _ -> fonts.FontsBigger())        ;tip="Increases the Text Size for both Editor and Log" }
    member val ToggleTheme       = {name= "Toggle Dark / Light Theme"     ;gesture= ""            ;icon= MenuIcon.ToggleTheme ;cmd= mkCmdSimple (fun _ -> toggleTheme())              ;tip="Switch between the dark and the light color theme.\r\nThe colors of the syntax highlighting are in the file SyntaxHighlightingFSharp.xshd, see the About menu." }
    member val FontSmaller       = {name= "Make Font Smaller"             ;gesture= "Ctrl + '-'"  ;icon= MenuIcon.FontSmaller ;cmd= mkCmdSimple (fun _ -> fonts.FontsSmaller())       ;tip="Decreases the Text Size for both Editor and Log" }
    member val CollapseFolding   = {name= "Collapse this folding"         ;gesture= "Ctrl + ["    ;icon= MenuIcon.Collapse    ;cmd = mkCmdSimple (fun _ -> Foldings.CollapseAtCaret())  ;tip="Folds the innermost un-collapsed region at the cursor." }
    member val ExpandFolding     = {name= "Expand this folding"          ;gesture= "Ctrl + ]"     ;icon= MenuIcon.Expand      ;cmd = mkCmdSimple (fun _ -> Foldings.ExpandAtCaret())   ;tip="Unfolds the collapsed region at the cursor." }

    member val CollapseCode      = {name= "Collapse all Code Foldings"    ;gesture= ""            ;icon= MenuIcon.CollapseAll     ;cmd= mkCmdSimple (fun _ -> curr().Folds.CollapseAll()) ;tip="Collapses all Code Foldings in this file" }
    member val CollapsePrim      = {name= "Collapse all first Code Foldings";gesture= ""          ;icon= MenuIcon.CollapsePrimary ;cmd= mkCmdSimple (fun _ -> curr().Folds.CollapsePrimary()) ;tip="Collapses primary Code Foldings, doesn't change secondary or tertiary foldings." }
    member val ExpandCode        = {name= "Expand all Code Foldings"      ;gesture= ""            ;icon= MenuIcon.ExpandAll       ;cmd= mkCmdSimple (fun _ -> curr().Folds.ExpandAll      ()) ;tip="Expands or unfold all Code Foldings in this file."  }
    member val PopOutToolTip     = {name= "Make Tooltip persistent"       ;gesture= "Ctrl + P"    ;icon= MenuIcon.Pin             ;cmd= mkCmdSimple (fun _ -> PopOut.create(grid,statusBar))  ;tip="Makes all currently showing ToolTip, TypeInfo or ErrorInfo windows persistent as pop up window." }

    // About Menu
    member val Help              = {name= "Homepage / Help"        ;gesture= ""              ;icon= MenuIcon.Help           ;cmd= mkCmdSimple (fun _ -> General.browseTo("https://github.com/goswinr/Fesh") |> ignore ) ;tip="Opens a browser window showing https://github.com/goswinr/Fesh/"  }
    member val SettingsFolder    = {name= "Open Settings Folder"  ;gesture= ""               ;icon= MenuIcon.SettingsFolder ;cmd= mkCmdSimple (fun _ -> config.RunContext.OpenSettingsFolder())                         ;tip="Opens the Folder where user settings such as default file content is saved." }
    member val AppFolder         = {name= "Open App Folder"       ;gesture= ""               ;icon= MenuIcon.AppFolder      ;cmd= mkCmdSimple (fun _ -> config.RunContext.OpenAppFolder())                              ;tip="Opens the Folder where this App (Fesh.exe) is loaded from." }
    member val OpenXshdFile      = {name= "Open and watch SyntaxHighlighting in VS Code" ;gesture= ""  ;icon= MenuIcon.SyntaxColors   ;cmd= mkCmdSimple (fun _ -> SyntaxHighlighting.openVSCode(fun () -> tabs.AllTabs |> Seq.map (fun t -> t.AvaEdit)))       ;tip="Opens the SyntaxHighlightingFSharp.xshd, file in VS Code.\r\nWatches the file for changes and reloads automatically." }
    //member val ReloadXshdFile  = {name= "Reload SyntaxHighlighting" ;gesture= "F10"            ;cmd= mkCmdSimple (fun _ -> SyntaxHighlighting.setFSharp(tabs.CurrAvaEdit,true))         ;tip="Reloads SyntaxHighlightingFSharp.xshd, this is useful for testing new highlighting files without a restart." }

    //--------------------------
    // Built in Commands from Avalonedit (listed as function so the can be created more than once( eg for menu; and context menu)
    //----------------------------
    member val Copy      = {name= "Copy"     ;gesture=  "Ctrl + C"   ;icon= MenuIcon.Copy    ;cmd= ApplicationCommands.Copy   ; tip="Copies selected text\r\nOr full current line if nothing is selected." }
    member val Cut       = {name= "Cut"      ;gesture=  "Ctrl + X"   ;icon= MenuIcon.Cut     ;cmd= ApplicationCommands.Cut    ; tip="Cuts selected text\r\nOr full current line if nothing is selected." }
    member val Paste     = {name= "Paste"    ;gesture=  "Ctrl + V"   ;icon= MenuIcon.Paste   ;cmd= ApplicationCommands.Paste  ; tip="Inserts text from Clipboard." }
    member val UnDo      = {name= "UnDo"     ;gesture=  "Ctrl + Z"   ;icon= MenuIcon.Undo    ;cmd= ApplicationCommands.Undo   ; tip="Undo last edit."  }
    member val ReDo      = {name= "ReDo"     ;gesture=  "Ctrl + Y"   ;icon= MenuIcon.Redo    ;cmd= ApplicationCommands.Redo   ; tip="Undo last undo."  }
    member val Find      = {name= "Find"     ;gesture=  "Ctrl + F"   ;icon= MenuIcon.Find    ;cmd= ApplicationCommands.Find   ; tip="Finds text of current selection." }
    member val Replace   = {name= "Replace"  ;gesture=  "Ctrl + H"   ;icon= MenuIcon.Replace ;cmd= ApplicationCommands.Replace; tip="Finds and replaces text for the current selection."  }

    member val ToUppercase       = {name= "To UPPERCASE"  ;gesture= ""               ;icon= MenuIcon.Uppercase ;cmd=AvalonEditCommands.ConvertToUppercase                                   ;tip="Converts the selected text to UPPERCASE."  }
    member val ToLowercase       = {name= "To lowercase"  ;gesture= ""               ;icon= MenuIcon.Lowercase ;cmd=AvalonEditCommands.ConvertToLowercase                                   ;tip="Converts the selected text to lowercase."  }
    member val ToTitleCase       = {name= "To Titlecase " ;gesture= ""               ;icon= MenuIcon.Titlecase ;cmd=AvalonEditCommands.ConvertToTitleCase                                   ;tip="Converts the selected text to Titlecase."  }

    member val DeleteLine     = {name= "Delete Line"          ;gesture= "Ctrl + D"          ;icon= MenuIcon.DeleteLine         ;cmd = AvalonEditCommands.DeleteLine         ; tip="Deletes the current line."  }
    member val DeleteNextWord = {name= "Delete Next Word"     ;gesture= "Ctrl + Del"        ;icon= MenuIcon.DeleteNextWord     ;cmd = EditingCommands.DeleteNextWord        ; tip="Deletes the word to the right of the caret." }
    member val DeletePrevWord = {name= "Delete Previous Word" ;gesture= "Ctrl + Backspace"  ;icon= MenuIcon.DeletePreviousWord ;cmd = EditingCommands.DeletePreviousWord    ; tip="Deletes the word to the left of the caret." }
    member val TrailWhite     = {name= "Removes Trailing Whitespace" ;gesture= "" ;icon= MenuIcon.TrailingWhitespace ;cmd = AvalonEditCommands.RemoveTrailingWhitespace  ; tip="Removes trailing whitespace from the selected lines (or the whole document if the selection is empty)." }

    // this shortcut is implemented in Avalonedit but I cant find out where the routed command class is
    //member val SelectLinesUp      = {name= "Select Lines Upwards"      ;gesture= "Shift + Up"     ;cmd = null ;tip="Not implemented yet"}
    //member val SelectLinesDown    = {name= "Select Lines Downwards"    ;gesture= "Shift + Down"   ;cmd = null ;tip="Not implemented yet"} //TODO!

    member val BoxSelLeftByCharacter  = {name= "Box Select Left By Character"  ;gesture= "Alt + Shift + Left"        ;icon= MenuIcon.BoxSelectLeftByCharacter  ;cmd= RectangleSelection.BoxSelectLeftByCharacter  ; tip="Expands the selection left by one character; creating a rectangular selection." }
    member val BoxSelRightByCharacter = {name= "Box Select Right By Character" ;gesture= "Alt + Shift + Right"       ;icon= MenuIcon.BoxSelectRightByCharacter ;cmd= RectangleSelection.BoxSelectRightByCharacter ; tip="Expands the selection right by one character; creating a rectangular selection." }
    member val BoxSelLeftByWord       = {name= "Box Select Left By Word"       ;gesture= "Ctrl + Alt + Shift + Left" ;icon= MenuIcon.BoxSelectLeftByWord       ;cmd= RectangleSelection.BoxSelectLeftByWord       ; tip="Expands the selection left by one word; creating a rectangular selection." }
    member val BoxSelRightByWord      = {name= "Box Select Right By Word"      ;gesture= "Ctrl + Alt + Shift + Right";icon= MenuIcon.BoxSelectRightByWord      ;cmd= RectangleSelection.BoxSelectRightByWord      ; tip="Expands the selection right by one word; creating a rectangular selection." }
    member val BoxSelUpByLine         = {name= "Box Select Up By Line"         ;gesture= "Alt + Shift + Up"          ;icon= MenuIcon.BoxSelectUpByLine         ;cmd= RectangleSelection.BoxSelectUpByLine         ; tip="Expands the selection up by one line; creating a rectangular selection." }
    member val BoxSelDownByLine       = {name= "Box Select Down By Line"       ;gesture= "Alt + Shift + Down"        ;icon= MenuIcon.BoxSelectDownByLine       ;cmd= RectangleSelection.BoxSelectDownByLine       ; tip="Expands the selection down by one line; creating a rectangular selection." }
    member val BoxSelToLineStart      = {name= "Box Select To Line Start"      ;gesture= "Alt + Shift + Home"        ;icon= MenuIcon.BoxSelectToLineStart      ;cmd= RectangleSelection.BoxSelectToLineStart      ; tip="Expands the selection to the start of the line; creating a rectangular selection." }
    member val BoxSelToLineEnd        = {name= "Box Select To Line End"        ;gesture= "Alt + Shift + End"         ;icon= MenuIcon.BoxSelectToLineEnd        ;cmd= RectangleSelection.BoxSelectToLineEnd        ; tip="Expands the selection to the end of the line; creating a rectangular selection." }

   // TODO add  all built in  DocumentNavigation shortcuts

    member this.Fonts = fonts

    /// Opens the file and selects the definition, or prints the assembly path to the log
    member this.GoToDefinitionOf(d:Definition) = goToDefinition d

    /// excluding the ones already provided by avalonedit
    member this.SetUpGestureInputBindings () =

            // NOTE :--------------------------------------------------------------------
            // some more gestures and selection depending  overwrites are defined in CursorBehavior.previewKeyDown
            // NOTE :--------------------------------------------------------------------

            let allCustomCommands = [|  //for setting up Key gestures below, excluding the ones already provided by avalonedit
                this.NewTab
                this.OpenFile
                this.OpenInVSCode
                //this.OpenTemplateFile
                this.Save
                //this.Export
                this.SaveAs
                //this.SaveIncrementing
                this.SaveAll
                this.Close
                // this.CloseDelete
                //this.SaveLog
                //this.SaveLogSel
                this.Comment
                this.UnComment
                this.ToggleComment
                //this.TrailWhite
                this.ToggleBoolean
                this.AlignCode
                this.CollapseFolding
                this.ExpandFolding
                //this.SwapLineDown     // handled via native keyboard hook see module KeyboardNative
                //this.SwapLineUp       // handled via native keyboard hook see module KeyboardNative
                this.SelectLine
                this.GoToDefinition
                //this.SwapWordLeft   // key gesture handled via previewKeyDown event in CursorBehavior module
                //this.SwapWordRight   // key gesture handled via previewKeyDown event in CursorBehavior module
                //this.SelectLinesUp   // implemented in AvalonEditB
                //this.SelectLinesDown // implemented in AvalonEditB
                this.RunAllText
                this.RunAllTextSave
                this.RunAllTxSaveClear
                this.RunCurrentLines
                this.RunSelectedText
                //this.RunTextFromCursor
                if config.Settings.GetBool(EvaluationTracker.SettingsStr,EvaluationTracker.onByDefault) then
                    this.MarkEval
                    this.RunTextTillCursor
                    this.EvalContinue

                this.GoToError
                this.ClearLog
                this.CancelFSI
                this.ResetFSI
                //if config.RunContext.IsHosted then this.ToggleSync
                this.CompileScriptSDK
                this.CompileScriptMSB
                //this.ToggleSplit
                this.ToggleLogSize
                this.ToggleLogLineWrap
                this.FontBigger
                this.FontSmaller
                this.PopOutToolTip
                //this.SettingsFolder
                //this.AppFolder
                //this.ReloadXshdFile
                |]


            // these functions parse the KeyGesture from a string defined above.
            // eg. "Ctrl + V" becomes KeyGesture(Key.V , ModifierKeys.Control)
            // this is to make sure the displayed gesture matches the actual gesture
            let getKey = function
                |"'-'"   -> Key.Subtract //|"'+'"   -> Key.Add // fails on gg.Split('+')
                |"Break" -> Key.Cancel
                |"Up"    -> Key.Up
                |"Down"  -> Key.Down
                |"/"     -> Key.OemQuestion // the '/' key next to right shift
                |"["     -> Key.OemOpenBrackets // the '[' key on Uk keyboard
                |"]"     -> Key.Oem6 // the ']' key on Uk keyboard
                | x -> match Key.TryParse(x,true) with
                       |true, k -> k
                       | _ -> log.PrintfnAppErrorMsg "*AllInputBindings: failed to parse cmd Key '%A'" x; Key.NoName

            let getModKey = function
                |"Ctrl" -> ModifierKeys.Control
                | x -> match ModifierKeys.TryParse(x,true) with
                       |true, mk -> mk
                       | _ -> log.PrintfnAppErrorMsg "*AllInputBindings: failed to parse ModifierKey '%A'" x; ModifierKeys.None

            try
                let bindings =
                    [|  for cmd in allCustomCommands do
                            match cmd.gesture.Trim() with
                            | "" -> log.PrintfnAppErrorMsg "*SetUpGestureInputBindings: Input gesture is empty for '%s'" cmd.name
                            | "Ctrl + '+'" | "Ctrl + +" | "Ctrl +" -> // because  gg.Split('+') would fail
                                yield InputBinding(cmd.cmd,  KeyGesture(Key.Add,ModifierKeys.Control))
                                yield InputBinding(cmd.cmd,  KeyGesture(Key.OemPlus,ModifierKeys.Control))// for microsoft surface keyboard
                            | "Ctrl + '-'" | "Ctrl + -" | "Ctrl -" -> // because  gg.Split('+') would fail
                                yield InputBinding(cmd.cmd,  KeyGesture(Key.Subtract,ModifierKeys.Control))
                                yield InputBinding(cmd.cmd,  KeyGesture(Key.OemMinus,ModifierKeys.Control))// for microsoft surface keyboard
                            | gg ->
                                yield
                                    match gg.Split('+') |> Array.map ( fun k -> k.Trim()) with
                                    | [| m1; m2; k |]   -> InputBinding(cmd.cmd,  KeyGesture(getKey k, getModKey m1 + getModKey m2))
                                    | [| m; k |]        -> InputBinding(cmd.cmd,  KeyGesture(getKey k, getModKey m))
                                    | [| k |]           -> InputBinding(cmd.cmd,  KeyGesture(getKey k))
                                    | _ ->
                                        log.PrintfnAppErrorMsg "*SetUpGestureInputBindings: failed to parse cmd Input gesture '%s' for '%s'" cmd.gesture cmd.name
                                        InputBinding(cmd.cmd,  KeyGesture(Key.None))
                                        // TODO check for memory leaks: https://github.com/icsharpcode/AvalonEdit/blame/master/ICSharpCode.AvalonEdit/Editing/TextAreaDefaultInputHandlers.cs#L71-L79

                    |]
                grid.FeshWindow.Window.InputBindings.AddRange (bindings)

                // to no redirect alt to the menu bar :
                grid.Tabs.Control.InputBindings.Add (InputBinding(this.RunSelectedText.cmd, KeyGesture(Key.Return , ModifierKeys.Alt))) |> ignore
                grid.Tabs.Control.InputBindings.Add (InputBinding(this.RunSelectedText.cmd, KeyGesture(Key.Enter  , ModifierKeys.Alt))) |> ignore
            with e ->
                log.PrintfnAppErrorMsg "*AllInputBindings: failed to create keyboard shortcuts: %A"e


