namespace Fesh.Config

open System.IO
open Fesh.Model


/// Watches the Settings.txt file and reloads the settings when another program changed it, e.g. a text editor.
/// The settings are reloaded on the UI thread, so the handlers of settings.Reloaded can change the UI.
/// The file changes from saving the settings are ignored by settings.Reload().
type SettingsFileWatcher (settings:Fittings.PersistentSettings, file:FileInfo) =
    let watcher = new FileSystemWatcher()

    let mutable version = 0 // to collapse several file system events in quick succession into one reload, only touched on the UI thread

    let reloadDelayed () =
        async{
            do! Async.SwitchToContext Fittings.SyncWpf.context
            version <- version + 1
            let v = version
            do! Async.Sleep 300 // wait till the other program is done writing, the waiting restarts on every new event
            do! Async.SwitchToContext Fittings.SyncWpf.context
            if v = version then
                try
                    settings.Reload() |> ignore // raises settings.Reloaded if any setting changed
                with e ->
                    IFeshLog.log.PrintfnAppErrorMsg "Failed to reload the settings from %s:%s%A" file.FullName System.Environment.NewLine e
            } |> Async.Start

    do
        try
            watcher.Path   <- file.DirectoryName
            watcher.Filter <- file.Name
            watcher.NotifyFilter <- NotifyFilters.LastWrite ||| NotifyFilters.FileName
            watcher.Changed.Add (fun _ -> reloadDelayed())
            watcher.Created.Add (fun _ -> reloadDelayed())
            watcher.Renamed.Add (fun _ -> reloadDelayed()) // some editors write to a temporary file and rename it
            watcher.EnableRaisingEvents <- true // must be after setting path and filters
        with e ->
            IFeshLog.log.PrintfnIOErrorMsg "Could not watch the settings file %s for changes:%s%A" file.FullName System.Environment.NewLine e

    // Using the watcher in a member makes it a field of this class.
    // Without that it would only be a local value of the constructor, and on .NET the garbage collector would remove it,
    // the pending file system notifications only keep a weak reference to it.
    interface System.IDisposable with
        member _.Dispose() = watcher.Dispose()


type Config (log:IFeshLog, startUpData:HostedStartUpData option, startupArgs:string[]) =

    let  runContext                 = new RunContext                  (startUpData)
    let  settings                   = new Fittings.PersistentSettings (runContext.SettingsFileInfo, IFeshLog.printError)
    let  recentlyUsedFiles          = new RecentlyUsedFiles           (runContext)
    let  openTabs                   = new OpenTabs                    (runContext, startupArgs)
    let  defaultCode                = new DefaultCode                 (runContext)
    let  scriptCompilerFsproj       = new ScriptCompilerFsproj        (runContext)
    let  autoCompleteStatistic      = new AutoCompleteStatistic       (runContext)
    let  nugetStatistic             = new NugetStatistic              (runContext)
    let  fsiArguments              = new FsiArguments                (runContext)
    let  foldingStatus              = new FoldingStatus               (runContext, recentlyUsedFiles)

    let mutable settingsWatcher : SettingsFileWatcher option = None // kept here for the lifetime of the app, an unreferenced FileSystemWatcher stops when it is garbage collected

    member this.RunContext                 = runContext
    member this.Settings                   = settings
    member this.RecentlyUsedFiles          = recentlyUsedFiles
    member this.OpenTabs                   = openTabs
    member this.DefaultCode                = defaultCode
    member this.ScriptCompilerFsproj       = scriptCompilerFsproj
    member this.AutoCompleteStatistic      = autoCompleteStatistic
    member this.NugetStatistic             = nugetStatistic
    member this.FsiArguments               = fsiArguments
    member this.FoldingStatus              = foldingStatus

    member this.Log                        = log

    /// Starts to reload the settings when another program changed the Settings.txt file.
    /// Call this after all handlers of Settings.Reloaded are added. Calling it again does nothing.
    member this.WatchSettingsFile() =
        if settingsWatcher.IsNone then
            settingsWatcher <- Some (new SettingsFileWatcher(settings, runContext.SettingsFileInfo))


