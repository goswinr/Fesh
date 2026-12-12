namespace Fesh

open System.Windows
open System
open Fittings.DependencyProps

open Fesh.Views
open Fesh.Config
open Fesh.Editor

//#nowarn "44" // for AppDomain.GetCurrentThreadId()

/// the main App holding all UI and interaction elements
/// this is passed on to hosting apps
type Fesh (config:Config,log:Log) =

    let feshWin = new FeshWindow(config)
    let win = feshWin.Window
    let tabs = new Tabs(config, log, feshWin)
    let tabsAndLog = new TabsAndLog(config, tabs, log, feshWin)

    let statusBar = FeshStatusBar(tabsAndLog)
    let commands = Commands(tabsAndLog, statusBar)
    let menu = Menu(config, commands, tabs, statusBar, log)
    let dockP = dockPanelVert(menu.Bar , tabsAndLog.Grid , statusBar.Bar)

    /// The evaluation that is compiling or running now, with its code.
    let mutable evaluating : option<Model.EvalRequest * string> = None

    /// The settings that are only read on startup, so a change in the Settings.txt file needs a restart.
    /// The other settings are either read on each use, or applied by their own handler of config.Settings.Reloaded.
    let settingsReadOnStartup = [|
        "IndentationSize"
        "asyncFsi"
        "fsiOutputQuiet"
        "FontEditor"
        "FontLog"
        "FontToolTip"
        NugetHints.SettingsStr
        EvaluationTracker.SettingsStr
        |]

    /// Called after the Settings.txt file was changed by another program and reloaded.
    let printReloadedSettings (keys:string[]) =
        let changes =
            keys
            |> Array.sort
            |> Array.map (fun k ->
                match config.Settings.TryGetString k with
                | Some v -> $"{k}={v}"
                | None   -> $"{k} (removed)")
            |> String.concat ", "
        log.PrintfnInfoMsg "Settings reloaded from %s: %s" config.RunContext.SettingsFileInfo.FullName changes
        match keys |> Array.filter (fun k -> Array.contains k settingsReadOnStartup) with
        | [||] -> ()
        | ks   -> log.PrintfnInfoMsg "Restart Fesh for these to take effect: %s" (String.concat ", " ks)

    do
        dockP.Margin <- Thickness(tabsAndLog.GridSplitterSize)

        commands.SetUpGestureInputBindings()

        win.AllowDrop <- true // so it works on tab bar
        win.Drop.Add (fun e -> DragAndDrop.onTabHeaders(tabs.AddFiles, e)) // text editor has it own drag event, this applies to all other area ( eg log, tab bar) except the editor (see handler)

        win.Content     <- dockP
        // the window background is set in FeshWindow via ThemeChrome.registerWindow, to the same color as the menu bar

        win.ContentRendered.Add(fun _    -> KeyboardNative.hookUpForAltKeys(win) )
        win.Closed.Add(         fun _    -> KeyboardNative.unHookForAltKeys() |> ignore )
        KeyboardNative.OnAltKeyCombo.Add(fun ac -> KeyboardShortcuts.altKeyCombo(ac) )

        win.Closing.Add( fun (e:ComponentModel.CancelEventArgs) ->
            // first check for running FSI
            match tabs.Fsi.AskIfCancellingIsOk () with
            | NotEvaluating   -> ()
            | YesAsync        -> tabs.Fsi.CancelIfAsync()
            | UserDoesntWantTo-> e.Cancel <- true // don't close window
            | NotPossibleSync -> () // cant show a dialog when in sync mode. show dialog from new thread ? TODO

            //second check for unsaved files if not already canceled
            if not e.Cancel then
                let canClose = tabs.AskForFileSavingToKnowIfClosingWindowIsOk()
                if not canClose then
                    e.Cancel <- true // don't close window
            )

        win.Closed.Add(fun _ ->  tabs.Fsi.TriggerShutDownThreadEv() )// to clean up threads

        win.ContentRendered.Add(fun _ -> tabs.CurrAvaEdit.Focus() |> ignore )


        tabs.Fsi.OnRuntimeError.Add(fun _ ->
            let w = win // because it might be hidden manually, or not visible from the start ( e.g. current script is evaluated in Fesh.Rhino)
            if w.Visibility <> Visibility.Visible || w.WindowState=WindowState.Minimized then win.Show() )
        tabs.Fsi.OnFsiEvalError.Add(fun _ ->
            let w = win // because it might be hidden manually, or not visible from the start ( e.g. current script is evaluated in Fesh.Rhino)
            if w.Visibility <> Visibility.Visible || w.WindowState=WindowState.Minimized then win.Show() )

        // Count the packages of the #r "nuget: ..." lines of each evaluation that completed without errors,
        // so that they are offered first in the completion list after #r "nuget:
        tabs.Fsi.OnCompiling.Add(fun evd -> evaluating <- Some (evd.request, evd.code))
        tabs.Fsi.OnCompletedOk.Add(fun req ->
            match evaluating with
            | Some (r, code) when Object.ReferenceEquals(r, req) ->
                evaluating <- None
                let names = NugetDirective.namesInCode code
                if names.Length > 0 then
                    for name in names do
                        config.NugetStatistic.Incr name
                    config.NugetStatistic.Save()
            | _ -> ()
            )

        // Reload the settings when the Settings.txt file is changed in a text editor.
        // The Log, TabsAndLog, Fonts, Menu and Initialize apply the changes to the theme, fonts and layout with their own handlers.
        config.Settings.Reloaded.Add printReloadedSettings
        config.WatchSettingsFile() // after all handlers are added


    member this.Config = config

    member this.Tabs= tabsAndLog.Tabs

    member this.Log = tabsAndLog.Log

    member this.StatusBar = statusBar

    member this.Menu = menu
    member this.Fsi = tabs.Fsi

    member this.Window = win

    member this.Commands = commands


