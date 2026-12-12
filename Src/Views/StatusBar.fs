namespace Fesh.Views


open System
open System.Windows
open System.Windows.Media
open System.Windows.Documents
open System.Windows.Controls
open System.Windows.Controls.Primitives // status bar

open AvalonEditB
open AvalonLog.Brush

open Fesh
open Fesh.Editor
open Fesh.Model
open Fittings // for TextBlockSelectable
open Fittings.DependencyProps


module MenuUtil =
    let menuItem (cmd:CommandInfo) =
        MenuItem(Header = cmd.name, InputGestureText = cmd.gesture, ToolTip = cmd.tip, Command = cmd.cmd, Icon = box (MenuIcons.image cmd.icon)):> Control

open MenuUtil

module StatusbarStyle =
    // the colors are in Theme.statusBar
    let textPadding = Thickness(4. , 1. , 4., 1. ) //left ,top, right, bottom)

    /// Rounds the corners of the colored background of a status, by clipping it.
    /// A TextBlock has no CornerRadius.
    let roundCorners (t:TextBlock) =
        t.SizeChanged.Add (fun e -> t.Clip <- RectangleGeometry(Rect(e.NewSize), 3.0, 3.0))

open StatusbarStyle
open System.Threading

type CheckerStatus (grid:TabsAndLog) as this =
    inherit TextBlock()

    let tabs = grid.Tabs
    let checkingTxt = "Checking for Errors ..."

    let mutable lastErrCount = -1
    let mutable lastFile : TextEditor = null

    /// To set the background again when the theme changes
    let mutable background : StatusBarColors -> SolidColorBrush = fun c -> c.wait

    let setBackground f =
        background <- f
        this.Background <- f Theme.statusBar


    let callCounter = ref 0L

    let getErrPanel(es:ErrorsBySeverity, addPersistInfo:bool) =
        let erk = es.errors.Count
        let wak = es.warnings.Count
        let ink = es.infos.Count
        let hik = es.hiddens.Count
        let maxShowCount = 4 // for each typ of error, the maximum number of errors to show
        makePanelVert [
            if erk>0 then
                if addPersistInfo then TextBlock(Text = "Click on text in statusbar or press Ctrl + E keys to scroll to first error.", FontSize = StyleState.fontSize * 0.75, FontStyle = FontStyles.Italic, Margin=Thickness 3.0)
                if addPersistInfo then TextBlock(Text = "Press Ctrl + P to persist this tooltip window.", FontSize = StyleState.fontSize * 0.75, FontStyle = FontStyles.Italic, Margin=Thickness 3.0)
                TextBlockSelectable(Text = "File: " + tabs.Current.FormattedFileName, FontSize = StyleState.fontSize * 0.8, Margin=Thickness 3.0 , TextWrapping = TextWrapping.Wrap)
                TextBlock(Text = "Errors:", FontSize = StyleState.fontSize , FontWeight = FontWeights.Bold )
            for e in Seq.truncate maxShowCount es.errors do
                TextBlockSelectable(Text = sprintf "• line %d: %s: %s" e.StartLine e.ErrorNumberText e.Message, FontSize = StyleState.fontSize * 0.9, Margin=Thickness 3.0 , TextWrapping = TextWrapping.Wrap)
            if erk > maxShowCount then
                TextBlock(Text = sprintf "• and %d more ..." (erk-maxShowCount), FontSize = StyleState.fontSize * 0.9)

            if wak>0 then
                TextBlock(Text="Warnings:", FontSize = StyleState.fontSize , FontWeight = FontWeights.Bold )
            for w in Seq.truncate maxShowCount es.warnings do
                TextBlockSelectable(Text = sprintf "• line %d: %s: %s" w.StartLine w.ErrorNumberText w.Message, FontSize = StyleState.fontSize * 0.9, Margin=Thickness 3.0 , TextWrapping = TextWrapping.Wrap)
            if wak > maxShowCount then
                TextBlock(Text = sprintf "• and %d more ..." (wak-maxShowCount), FontSize = StyleState.fontSize * 0.9)

            if ink>0 then
                TextBlock(Text="Infos:", FontSize = StyleState.fontSize , FontWeight = FontWeights.Bold )
            for i in Seq.truncate maxShowCount es.infos do
                TextBlockSelectable(Text = sprintf "• line %d: %s: %s" i.StartLine i.ErrorNumberText i.Message, FontSize = StyleState.fontSize * 0.9, Margin=Thickness 3.0, TextWrapping = TextWrapping.Wrap )
            if ink > maxShowCount then
                TextBlock(Text = sprintf "• and %d more ..." (ink-maxShowCount), FontSize = StyleState.fontSize * 0.9)

            if hik>0 then
                TextBlock(Text="Hidden Infos:", FontSize = StyleState.fontSize , FontWeight = FontWeights.Bold )
            for h in Seq.truncate maxShowCount es.hiddens do
                TextBlockSelectable(Text = sprintf "• line %d: %s: %s" h.StartLine h.ErrorNumberText h.Message, FontSize = StyleState.fontSize * 0.9, Margin=Thickness 3.0, TextWrapping = TextWrapping.Wrap )
            if hik > maxShowCount then
                TextBlock(Text = sprintf "• and %d more ..." (ink-maxShowCount), FontSize = StyleState.fontSize * 0.9)
            ]


    let updateCheckState(checkState:FileCheckState)=
        let callID = Interlocked.Increment callCounter
        match checkState with
        | Done res ->
            //IFeshLog.log.PrintfnDebugMsg $"checking  Done. Arrived in status bar with {res.checkRes.Diagnostics.Length} msgs"
            let es = res.errors
            let erWas = es.errorsAndWarnings

            if erWas.Count = 0 then
                if lastErrCount <> 0  || lastFile <> tabs.Current.Editor.AvaEdit then // no UI update needed in this case
                    this.Text <- "No compiler errors"
                    setBackground (fun c -> c.ok)
                    this.ToolTip <- "FSharp Compiler Service found no Errors in"+ Environment.NewLine + tabs.Current.FormattedFileName
                    lastFile <- tabs.Current.Editor.AvaEdit
                    lastErrCount <- 0

            else
                lastFile <- tabs.Current.Editor.AvaEdit
                lastErrCount <- erWas.Count
                erWas.Sort(fun x y -> Operators.compare x.StartLine y.StartLine)// sort because we are not sure if they are already sorted

                let erk = es.errors.Count
                let wak = es.warnings.Count
                if wak > 0 && erk > 0 then
                    this.Text <- sprintf " %d compiler errors, %d warnings, first one on line: %d" erk wak erWas.[0].StartLine
                    setBackground (fun c -> c.err)
                elif wak > 0 then
                    this.Text <- sprintf " %d compiler warnings, first one on line %d" wak erWas.[0].StartLine
                    setBackground (fun c -> c.warn)
                elif erk > 0 then
                    this.Text <- sprintf " %d compiler errors, first one on line: %d" erk erWas.[0].StartLine
                    setBackground (fun c -> c.err)
                else
                    this.Text <- $"No compiler errors, {es.hiddens.Count + es.infos.Count} Infos"
                    setBackground (fun c -> c.ok)

                let tip = new ToolTip(Content = getErrPanel(es, true) )
                tip.Placement <- Primitives.PlacementMode.Top //https://docs.microsoft.com/en-us/dotnet/framework/wpf/controls/popup-placement-behavior
                tip.VerticalOffset <- -6.0
                this.ToolTip <- tip

        | WaitForCompl _  -> ()
        | WaitForErr _| NotChecked ->
            async{
                do! Async.Sleep 200 // delay to only show check in progress massage if it takes long, otherwise just show results via on checked event
                match IEditor.current with
                |None -> ()
                |Some e ->
                    match e.FileCheckState with
                    | Done _ -> () //now need to update, the newer call takes care of this.
                    | WaitForCompl _  -> () // don't show when completion window is open
                    | WaitForErr _ | NotChecked ->
                        if callCounter.Value = callID then
                            lastErrCount <- -1
                            this.Text <- checkingTxt
                            setBackground (fun c -> c.wait) //originalBackGround
                            this.ToolTip <- sprintf "Checking %s for Errors ..." tabs.Current.FormattedFileName
            } |> Async.StartImmediate

    do
        lastErrCount <- -1
        this.Padding <-textPadding
        roundCorners this
        this.Text <- checkingTxt
        setBackground (fun c -> c.wait) //originalBackGround
        Theme.Changed.Add (fun () -> this.Background <- background Theme.statusBar)

        tabs.OnTabChanged.Add (fun _ -> TypeInfo.LogErrors.Clear()) // to show old errors in new tab again
        tabs.OnTabChanged.Add (fun t -> updateCheckState(t.Editor.FileCheckState))
        Checker.CheckingStateChanged.Add updateCheckState
        this.MouseLeftButtonDown.Add ( fun _ -> CheckerStatus.goToNextSegment(grid.Tabs.Current.Editor))


    member this.GetErrorPanelCached(ed:IEditor) =
        match ed.FileCheckState with
        | Done res -> Some (getErrPanel(res.errors,false))
        | _ -> None

    static member goToNextSegment(ed:Editor) =
        match ErrorUtil.getNextSegment(ed) with
        |None -> ()
        |Some seg ->  ed.Folds.GoToOffsetAndUnfold (seg.Offset, seg.Length, false)

type FsiRunStatus (grid:TabsAndLog) as this =
    inherit TextBlock()

    /// To set the background again when the theme changes
    let mutable background : StatusBarColors -> SolidColorBrush = fun c -> c.wait

    let setBackground f =
        background <- f
        this.Background <- f Theme.statusBar

    let grayRun (txt:string) = new Run (txt, Foreground = Theme.statusBar.grayText, Tag = "gray")

    do
        this.Padding <- textPadding
        roundCorners this
        this.Inlines.Add ("FSI is initializing . . .")
        setBackground (fun c -> c.wait) //originalBackGround
        Theme.Changed.Add (fun () ->
            this.Background <- background Theme.statusBar
            for i in this.Inlines do
                if i.Tag = box "gray" then i.Foreground <- Theme.statusBar.grayText
            )
        //this.ContextMenu <- makeContextMenu [ menuItem cmds.CancelFSI ]
        this.ToolTip <- "Shows if FSI is compiling or running the code. This is the same for all tabs. Only one script can run at the time."

        let showCompiling (request:EvalRequest) =
            setBackground (fun c -> c.active)
            this.Inlines.Clear()
            match request.editor.FilePath with
            |Deleted fi|SetTo fi ->
                match request.amount with
                | All                 ->  this.Inlines.Add(grayRun "FSI is compiling "          )
                | ContinueFromChanges ->  this.Inlines.Add(grayRun "FSI continues to compiling ")
                | FsiSegment _        ->  this.Inlines.Add(grayRun "FSI is compiling a part of ")
                this.Inlines.Add( new Run (fi.Name, FontFamily = StyleState.fontEditor) )
                this.Inlines.Add( grayRun " . . ."                                              )
            |NotSet dummyName ->
                this.Inlines.Add( "FSI is compiling "+dummyName + " . . ." )

        grid.Tabs.Fsi.OnCompiling.Add(fun evalData -> showCompiling evalData.request)
        grid.Tabs.Fsi.OnCompilingNextPart.Add showCompiling // after a part of the code ran, e.g. a file loaded with #load

        grid.Tabs.Fsi.OnEmitting.Add(fun codeToEval ->
            setBackground (fun c -> c.running)
            this.Inlines.Clear()
            match codeToEval.editor.FilePath with
            |Deleted fi|SetTo fi ->
                match codeToEval.amount with
                | All                 ->  this.Inlines.Add(grayRun "FSI is running ")
                | ContinueFromChanges ->  this.Inlines.Add(grayRun "FSI continues to run "   )
                | FsiSegment _        ->  this.Inlines.Add(grayRun "FSI is running a part of ")
                this.Inlines.Add( new Run (fi.Name, FontFamily = StyleState.fontEditor) )
                this.Inlines.Add( grayRun " . . ."                                           )
            |NotSet dummyName ->
                this.Inlines.Add( "FSI is running "+dummyName + " . . ." )
            )

        grid.Tabs.Fsi.OnIsReady.Add(fun _ ->
            this.Inlines.Clear()
            this.Inlines.Add("FSI is ready")
            setBackground (fun c -> c.ok))

type FsiOutputStatus (grid:TabsAndLog) as this =
    inherit TextBlock()
    let onTxt = "FSI prints to log window"
    let offTxt = "FSI is quiet"
    let isOff () = grid.Config.Settings.GetBool ("fsiOutputQuiet", false)
    do
        this.Padding <- textPadding
        this.Text <- if isOff() then offTxt else onTxt
        this.ToolTip <- "Click here to enable or disable the default output from fsi in the log window\r\n(This will also reset FSI.)"
        this.MouseLeftButtonDown.Add ( fun _ ->
            if isOff() then
                this.Text <- onTxt
                grid.Config.Settings.SetBool ("fsiOutputQuiet", false)
            else
                this.Text <- offTxt
                grid.Config.Settings.SetBool ("fsiOutputQuiet", true)
            grid.Tabs.Fsi.Initialize()
            )

type AsyncStatus (grid:TabsAndLog) as this =
    inherit TextBlock()
    let fsi = grid.Tabs.Fsi
    let isAsync = grid.Config.Settings.GetBool ("asyncFsi", false)
    let sync = "FSI evaluation mode: Synchronous"
    let asyn = "FSI evaluation mode: Asynchronous"

    do
        this.Padding <- textPadding
        this.Text <- if isAsync then asyn else sync
        this.ToolTip <- "Click to switch between synchronous and asynchronous evaluation in FSI,\r\nsynchronous is needed for UI interaction,\r\nasynchronous allows easy cancellation and keeps the editor window alive"
        this.MouseDown.Add(fun _ -> fsi.ToggleSync()) //done in fsi module      // TODO better make it dependent on commands , not fsi
        fsi.OnModeChanged.Add(function
            | InSync             -> this.Text <- sync
            | AsyncMode          -> this.Text <- asyn  )

#nowarn "44" //for obsolete grid.Log.AvalonLog.AvalonEdit

type SelectedEditorTextStatus (grid:TabsAndLog) as this =
    inherit TextBlock()
    let noSelTxt = new Run ("no selection in Editor", Foreground = Theme.statusBar.inactiveText) //Editor Selection Highlighting"
    let tipText = "Highlights and counts the occurrences of the currently selected Text in the current Editor.\r\nMinimum two characters and no line breaks.\r\nClick here to scroll through all occurrences."
    let mutable scrollToIdx = 0

    let fillStatusMarkLog triggerNext  =
        let sel = grid.Tabs.Current.Editor.DrawingServices.selection
        if triggerNext then
            match grid.Log.SelectionHighlighter with
            |Some logHiLi -> logHiLi.MarkInLog(sel.Word)
            |None         -> IFeshLog.log.PrintfnAppErrorMsg "Log.SelectionHighlighter not set up"

        if sel.Offsets.Count = 0 then
            this.Inlines.Clear()
            this.Inlines.Add noSelTxt
        else
            this.Inlines.Clear()
            this.Inlines.Add( $"%d{sel.Offsets.Count} of "  )
            this.Inlines.Add( new Run (sel.Word, FontFamily = StyleState.fontEditor, Background = Theme.editor.selectionHighlight))
            this.Inlines.Add( $" (%d{sel.Word.Length} Chars) " )

    do
        this.Padding <- textPadding
        this.ToolTip <- tipText
        this.Inlines.Add noSelTxt
        SelectionHighlighting.GlobalFoundSelectionsEditor.Add(fillStatusMarkLog)
        Theme.Changed.Add (fun () -> noSelTxt.Foreground <- Theme.statusBar.inactiveText; fillStatusMarkLog false)

        // on each click loop through all locations where text appears
        this.MouseDown.Add ( fun _ -> // press mouse to scroll to them
            let ed = grid.Tabs.Current.Editor
            let sel = ed.DrawingServices.selection
            if sel.Offsets.Count > 0 then
                //ed.AvaEdit.Focus() |> ignore
                if scrollToIdx >= sel.Offsets.Count then scrollToIdx <- 0
                let ed = grid.Tabs.Current.Editor
                let off = sel.Offsets.[scrollToIdx]
                if off < ed.AvaEdit.Document.TextLength then
                    ed.Folds.GoToOffsetAndUnfold(off, sel.Word.Length,  true )
                    scrollToIdx <- scrollToIdx + 1
                else
                    scrollToIdx <- 0
            )

type SelectedLogTextStatus (grid:TabsAndLog) as this =
    inherit TextBlock()
    let log = grid.Log
    let noSelTxt = new Run ("no selection in Log", Foreground = Theme.statusBar.inactiveText) //Log Selection Highlighting "
    let tipText = "Highlights and counts the occurrences of the currently selected Text in the Log output.\r\nMinimum two characters and no line breaks.\r\nClick here to scroll through all occurrences."
    let mutable scrollToIdx = 0

    let setStatusMarkEd triggerNext =
        match log.SelectionHighlighter with
        |None -> IFeshLog.log.PrintfnAppErrorMsg "Log.SelectionHighlighter not set up"
        |Some hiLi ->
            if triggerNext then
                grid.Tabs.Current.Editor.DrawingServices.selection.RedrawMarksInEditor(hiLi.Word)

            if hiLi.Offsets.Count = 0 then
                this.Inlines.Clear()
                this.Inlines.Add noSelTxt
            else
                this.Inlines.Clear()
                this.Inlines.Add( sprintf $"%d{hiLi.Offsets.Count} of ")
                this.Inlines.Add( new Run (hiLi.Word, FontFamily = StyleState.fontEditor, Background = Theme.log.selectionHighlight))
                this.Inlines.Add( sprintf " (%d Chars) " hiLi.Word.Length)

    do
        this.Padding <- textPadding
        this.ToolTip <- tipText
        this.Inlines.Add noSelTxt
        SelectionHighlighting.FoundSelectionsLog.Add(setStatusMarkEd)
        Theme.Changed.Add (fun () -> noSelTxt.Foreground <- Theme.statusBar.inactiveText; setStatusMarkEd false)

        // on each click loop through all locations where text appears
        this.MouseDown.Add ( fun _ -> // press mouse to scroll to them
            match log.SelectionHighlighter with
            |None      -> ()
            |Some hiLi ->
                if hiLi.Offsets.Count > 0 then
                    if scrollToIdx >= hiLi.Offsets.Count then scrollToIdx <- 0
                    let off = hiLi.Offsets.[scrollToIdx]
                    let doc = log.AvalonEditLog.Document
                    if off < doc.TextLength then
                        //log.AvalonEditLog.Focus() |> ignore
                        //match log.Folds with Some f -> f.GoToOffsetAndUnfold(off, sel.Word.Length, true )  |None ->()
                        let ln = doc.GetLineByOffset(off)
                        log.AvalonEditLog.ScrollTo(ln.LineNumber,1)
                        log.AvalonEditLog.Select(off, hiLi.Word.Length)
                        scrollToIdx <- scrollToIdx + 1
                    else
                        scrollToIdx <- 0
            )

        // this event is added in Log highLighter constructor, so that this happens only once !
        grid.Tabs.OnTabChanged.Add ( fun _ -> grid.Tabs.Current.Editor.DrawingServices.selection.TriggerGlobalFoundSelectionEditorEv())

type FeshStatusBar (grid:TabsAndLog)  =
    let bar = new Primitives.StatusBar()

    let addSep (side:Dock) =
        let s = new Separator()
        DockPanel.SetDock(s,side)
        bar.Items.Add s |> ignore


    let add (side:Dock) (e:UIElement) =
        let bi = new StatusBarItem(Content=e)
        DockPanel.SetDock(bi,side)
        bar.Items.Add bi |> ignore


    let fsi = FsiRunStatus (grid)
    let errs = CheckerStatus(grid)
    do
        add    Dock.Left  <| errs // on very left
        addSep Dock.Left
        add    Dock.Left  <| SelectedEditorTextStatus(grid)
        addSep Dock.Left
        add    Dock.Left  <| SelectedLogTextStatus(grid)
        addSep Dock.Left

        add    Dock.Right <| fsi // on very right
        addSep Dock.Right
        add    Dock.Right <| FsiOutputStatus(grid)
        addSep Dock.Right

        if grid.Config.RunContext.CanRunAsync then
            add    Dock.Right  <|  AsyncStatus(grid)
            addSep Dock.Right

        bar.Items.Add (new StatusBarItem()) |> ignore // to fill remaining gap


    member this.Bar =  bar

    member this.FsiStatus = fsi

    member this.CheckerStatus = errs




