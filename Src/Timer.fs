namespace Fesh

open System
open System.Diagnostics

/// A performance timer that also counts the garbage collections of each generation, like the  #time "on"  directive of FSI.
/// It does not force a garbage collection before it starts, so a measured time may include collecting garbage of earlier work.
/// The timer starts immediately when created.
/// Used for the startup and evaluation times that are printed with 'printTimings=True' in the Settings.txt file.
type Timer private (fromProcessStart:bool) =

    let numGC = GC.MaxGeneration

    let gcCounts () = [| for i in 0 .. numGC -> GC.CollectionCount i |]

    /// The time that passed before the stopwatch started.
    let mutable offset =
        if fromProcessStart then
            try
                use p = Process.GetCurrentProcess()
                DateTime.Now - p.StartTime
            with _ -> TimeSpan.Zero // e.g. if access to the process is denied
        else
            TimeSpan.Zero

    /// The garbage collection counts at the start, all zero at the start of the process.
    let mutable gcAtStart = if fromProcessStart then Array.zeroCreate (numGC + 1) else gcCounts()

    let stopWatch = Stopwatch.StartNew()

    let elapsed () = offset + stopWatch.Elapsed

    let formatGCs () =
        gcCounts()
        |> Array.mapi (fun i c -> sprintf "gen%d: %d" i (c - gcAtStart.[i]))
        |> String.concat ", "

    let restart () =
        offset <- TimeSpan.Zero
        gcAtStart <- gcCounts()
        stopWatch.Restart()

    /// Starts now.
    new() = Timer(false)

    /// Formats a time span, e.g. '0.123 ms', '12.3 ms', '1.23 s', '12.3 s' or '2 min 3 s'.
    static member Format (t:TimeSpan) =
        let ms = t.TotalMilliseconds
        if ms < 0.001 then "less than 0.001 ms"
        elif ms < 1.0 then sprintf "%.3f ms" ms         //less than 1  millisec
        elif ms < 10. then sprintf "%.2f ms" ms         //less than 10 millisec
        elif ms < 1e3 then sprintf "%.1f ms" ms         //less than 1  sec
        elif ms < 1e4 then sprintf "%.2f s" (ms/1e3)    //less than 10 sec
        elif ms < 6e4 then sprintf "%.1f s" (ms/1e3)    //less than 1 min
        else      sprintf "%.0f min %.0f s" (Math.Floor (ms/6e4)) ((ms % 6e4)/1e3)

    /// Counts from the start of the process, so it includes loading the .NET runtime.
    /// The garbage collections are counted from the start of the process too.
    static member SinceProcessStart() = Timer(true)

    /// The name of the bool in the Settings.txt file that turns on printing the startup and evaluation times. Off by default.
    static member SettingsStr = "printTimings"

    /// Time since the start or the last tic.
    member _.Elapsed : TimeSpan = elapsed()

    /// Time since the start or the last tic, e.g. '1.23 s'. Does not reset the timer.
    member _.TimeText = Timer.Format (elapsed())

    /// Garbage collections since the start or the last tic, e.g. 'gen0: 3, gen1: 0, gen2: 0'. Does not reset the timer.
    member _.GCText = formatGCs()

    /// Time and garbage collections since the start or the last tic, e.g. '1.23 s (GC gen0: 3, gen1: 0, gen2: 0)'.
    /// Does not reset the timer.
    member this.Text = sprintf "%s (GC %s)" this.TimeText this.GCText

    /// Returns time and garbage collections since the last tic (or toc) as string, resets the clock.
    member this.tocEx =
        let txt = this.Text
        restart()
        txt

    /// Returns time since the last tic (or toc) as string, resets the clock.
    member _.toc =
        let txt = Timer.Format (elapsed())
        restart()
        txt

    /// Resets and starts the timer.
    member _.tic() = restart()

    /// Stops the timer.
    member _.stop() = stopWatch.Stop()

    /// The timer for the startup of Fesh.
    /// For the standalone app it counts from the start of the process.
    /// For the hosted editor Initialize.everything replaces it with one that starts there.
    static member val InstanceStartup = Timer.SinceProcessStart() with get, set

    /// An instance of a timer to be used to measure redraw performance.
    static member val InstanceRedraw = Timer()
