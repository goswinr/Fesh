namespace Fesh.Editor

open System
open System.Windows.Media
open System.Collections.Generic

open AvalonEditB
open AvalonLog.Brush

open Fesh
open Fesh.Model
open Fesh.Util
open Fesh.Util.General
open AvalonEditB.Document
open AvalonEditB.Rendering


type BracketKind =
    // Opening Brackets:
    | OpAnRec // {|
    | OpArr   // [|

    | OpRect  // [
    | OpCurly // {
    | OpRound // (

    // Closing Brackets:
    | ClAnRec // |}
    | ClArr   // |]

    | ClRect
    | ClCurly
    | ClRound

[<Struct>]
type BracketInfo = {
    bracket: BracketKind
    off:int
    lnNo:int
    color:Action<VisualLineElement>
    idx:int
    }

type RedrawSegment(startOffset,  endOffset)  =
    member s.Offset      = startOffset
    member s.EndOffset   = endOffset
    member s.Length      = endOffset - startOffset

    override s.ToString() = $"RedrawSegment form: {s.Offset}, len:{s.Length}"

    interface ISegment with
        member s.Offset      = startOffset
        member s.EndOffset   = endOffset
        member s.Length      = endOffset - startOffset

    member t.Merge (o:RedrawSegment) =
        new RedrawSegment(
            min t.Offset o.Offset,
            max t.EndOffset o.EndOffset )

module Render =

    let inline setTextColor (b:SolidColorBrush) (el:Rendering.VisualLineElement) =
        el.TextRunProperties.SetForegroundBrush(b)

    let inline setBgColor (b:SolidColorBrush) (el:Rendering.VisualLineElement) =
        el.TextRunProperties.SetBackgroundBrush(b)

module ParseBrackets =

    [<Struct>]
    type Bracket = {
        kind: BracketKind
        from:int
        }

    /// The depth of a MultiLineComment is 1 for a comment that is not nested in another comment
    type MuliLineState = RegCode | MultiLineComment of depth:int | SimpleString| RawAtString | RawTripleString

    let findAll(lns:CodeLineTools.CodeLines, id) : ResizeArray<ResizeArray<Bracket>> option=
        let code = lns.FullCode

        let brss = ResizeArray<ResizeArray<Bracket>>()

        let readLine(brs:ResizeArray<Bracket>, prevState: MuliLineState, firstIdx, lastIdx) : MuliLineState =

            let rec skipChar chr i :int =
                if i=lastIdx then
                    Int32.MaxValue // char flows over to the next line (invalid F# char literal)
                else
                    match chr with
                    | ''' -> i+1 // first char after char literal
                    |  _  -> skipChar code[i+1] (i+1)

            /// for simple strings
            let rec skipString chr i :int  =  // give the character and it's index
                if i=lastIdx then
                    match chr  with
                    | '"'  -> i+1
                    |  _   -> Int32.MaxValue // string flows over to the next line
                else
                    let next = code[i+1]
                    match chr, next with
                    | '"' ,  _  ->
                        i+1 // first char after string
                    | '\\', '"' ->
                        if i+1 = lastIdx then
                            Int32.MaxValue // string flows over to the next line
                        else
                            skipString code[i+2] (i+2) // jump over escaped quote \"
                    | '\\', '\\' ->
                        if i+1 = lastIdx then
                            Int32.MaxValue // string flows over to the next line
                        else
                            skipString code[i+2] (i+2) // jump over escaped backslash \\

                    |  _  ->
                        skipString next (i+1)

            /// for strings starting with @"
            let rec skipRawAtString chr i :int =  // give the character and it's index
                if i=lastIdx then
                    match chr  with
                    | '"'  -> i+1 //
                    |  _   -> Int32.MaxValue // string flows over to the next line
                else
                    match chr with
                    | '"'  -> i + 1 // first char after  @string
                    | _    -> skipRawAtString code[i+1] (i+1)

            /// for strings starting with """
            let rec skipRawTrippleString chr next i :int =  // give this character and the next character and this index
                if i+2 <= lastIdx then
                    let next2 = code[i+2]
                    match chr, next, next2 with
                    | '"' , '"' , '"'   -> i+3 // first char after  multiline string
                    | _                 -> skipRawTrippleString next next2 (i+1)
                else
                    Int32.MaxValue

            /// Multi line comments can be nested, depth is the count of comments that are open at i.
            let rec skipMultiLineComment depth i : MuliLineState =
                if i+1 <= lastIdx then
                    match code[i], code[i+1] with
                    | '(', '*' ->
                        if i+2 <= lastIdx && code[i+2] = ')' then
                            skipMultiLineComment depth (i+3) // (*) is just text inside a comment, it does not open or close one
                        else
                            skipMultiLineComment (depth+1) (i+2) // a nested comment starts
                    | '*', ')' ->
                        if   depth > 1      then skipMultiLineComment (depth-1) (i+2) // a nested comment ends
                        elif i+2 <= lastIdx then charLoop code[i+2] (i+2) // first char after multiline comment
                        else                     RegCode
                    | _ ->
                        skipMultiLineComment depth (i+1)
                else
                    MultiLineComment depth // comment flows over to the next line


            and charLoop chr i : MuliLineState =

                let inline pushExit      br = brs.Add {kind=br; from = i} ; RegCode
                let inline pushOne  next br = brs.Add {kind=br; from = i} ; charLoop next      (i+1)
                let inline pushTwo       br = brs.Add {kind=br; from = i} ; if i + 2 <= lastIdx then charLoop code[i+2] (i+2) else RegCode

                let flowOnOrOver (state:MuliLineState) ii =
                    match ii with
                    | Int32.MaxValue -> state
                    | jj             -> if jj <= lastIdx then charLoop code[jj] jj else RegCode


                if i > lastIdx then // exit loop, end of line reached
                    //eprintfn $"i{i} > lastIdx{lastIdx} is unexpected: prevState{prevState}"
                    RegCode

                elif i = lastIdx then // i is the last char on this line
                    match chr with
                    | '[' -> pushExit OpRect
                    | '(' -> pushExit OpRound
                    | '{' -> pushExit OpCurly
                    | ']' -> pushExit ClRect
                    | ')' -> pushExit ClRound
                    | '}' -> pushExit ClCurly
                    | '"' -> SimpleString // a regular string starts at the end of the line and flows over to the next line
                    |  _  -> RegCode // just exit loop

                else // i < lastIdx, check a pair inside the line
                    let next = code[i+1]
                    match chr,next with
                    | '/','/' -> RegCode // a comment starts, don't parse rest of line
                    | '(','*' -> if i + 2 <= lastIdx then // a multi line comment starts
                                    let next2 = code[i+2]
                                    if next2 = ')' then // (*) is the multiplication operator, not a comment
                                        brs.Add {kind=OpRound; from = i}
                                        brs.Add {kind=ClRound; from = i+2}
                                        if i + 3 <= lastIdx then charLoop code[i+3] (i+3) else RegCode
                                    else
                                        skipMultiLineComment 1 (i+2)
                                 else
                                    MultiLineComment 1 //the line ends immediately after (*

                    | '{','|' -> pushTwo OpAnRec
                    | '[','|' -> pushTwo OpArr
                    | '|','}' -> pushTwo ClAnRec
                    | '|',']' -> pushTwo ClArr
                    | '[', _  -> pushOne next OpRect
                    | '(', _  -> pushOne next OpRound
                    | '{', _  -> pushOne next OpCurly
                    | ']', _  -> pushOne next ClRect
                    | ')', _  -> pushOne next ClRound
                    | '}', _  -> pushOne next ClCurly
                    | '"','"' -> if i + 2 <= lastIdx then
                                    let next2 = code[i+2]
                                    if next2 = '"' then // a multiline string starts,
                                        //skipRawTrippleString next next2 (i+2)  |> flowOnOrOver RawTripleString // TODO does this fail on four quotes ?
                                        if i + 4 <= lastIdx then // check if multiline string can be closed on same line
                                            skipRawTrippleString code[i+3] code[i+4] (i+3)  |> flowOnOrOver RawTripleString // TODO does this fail on four quotes ?
                                        else
                                            RawTripleString
                                    else
                                        charLoop next2 (i+2) // just an empty string, line continue
                                 else
                                    RegCode // just an empty string, line ends

                    | '@','"' -> if i + 2 <= lastIdx then
                                    let next2 = code[i+2]
                                    skipRawAtString next2 (i+2) |> flowOnOrOver RawAtString  //a @string starts,
                                 else
                                    RawAtString // the line ends immediately after @"

                    | '"',   _  -> skipString next (i+1)  |> flowOnOrOver SimpleString //a  regular string starts,

                    | ''', '\\' ->  if i + 3 <= lastIdx then // an escaped char literal starts,
                                        let next3 = code[i+3] //skip the first char after '\ it might be a ' or a " .
                                        skipChar next3 (i+3) |> flowOnOrOver RegCode // skipChar because this might be a long unicode escaped char literal
                                    else
                                        RegCode // the line ends immediately after '"' or '''

                    | ''',  _  ->   if i + 2 <= lastIdx && code[i+2] = ''' then // a regular char literal starts, its length is 3
                                        if i + 3 <= lastIdx then
                                            let next3 = code[i+3] // the char after '''
                                            charLoop next3 (i+3) // jump over the char literal
                                        else
                                            RegCode // the line ends with the char literal, e.g. '('
                                    else
                                        // might be a generic type like 'T or a malformed char literal
                                        charLoop next (i+1) // just move on to next char

                    | _       -> charLoop next (i+1)

            if firstIdx > lastIdx then // empty line
                prevState
            else
                let flowOnOrOver (state:MuliLineState) ii =
                    match ii with
                    | Int32.MaxValue -> state
                    | jj             -> if jj <= lastIdx then charLoop code[jj] jj else  RegCode

                match prevState with
                | RegCode          -> charLoop              code[firstIdx] firstIdx
                | SimpleString     -> skipString            code[firstIdx] firstIdx |> flowOnOrOver SimpleString
                | RawAtString      -> skipRawAtString       code[firstIdx] firstIdx |> flowOnOrOver RawAtString
                | MultiLineComment depth -> skipMultiLineComment depth firstIdx
                | RawTripleString  ->
                    if firstIdx < lastIdx then skipRawTrippleString code[firstIdx] code[firstIdx+1] firstIdx |> flowOnOrOver RawTripleString
                    else RawTripleString


        /// returns true if all lines are looped
        let rec lineLoop (lineState:MuliLineState) lnNo =
            if lnNo > lns.LastLineIdx then
                Some brss // looped till end
            else
                match lns.GetLine(lnNo, id) with
                |ValueNone -> None // loop aborted
                |ValueSome l ->
                    let brs = new ResizeArray<Bracket>()
                    let newLineState = readLine (brs, lineState , l.offStart + l.indent, l.offStart + l.len - 1 )
                    brss.Add brs
                    lineLoop newLineState (lnNo + 1)

        lineLoop RegCode 0 // start at 0 even though the 0 line is always empty

    let getBLen = function
        | OpAnRec -> 2
        | OpArr   -> 2
        | ClAnRec -> 2
        | ClArr   -> 2
        | OpRect  -> 1
        | OpCurly -> 1
        | OpRound -> 1
        | ClRect  -> 1
        | ClCurly -> 1
        | ClRound -> 1

    type BracketPair = {
        line:int
        from:int
        till:int
        kind:BracketKind
        nestingDepth:int
        mutable other:BracketPair option
        }

    /// grouped by lines
    let findAllPairs(bss: ResizeArray<ResizeArray<Bracket>>) :BracketPair[][] =
        // find matching brackets and colors via a Stack
        let stack = Collections.Generic.Stack<BracketPair>()

        let pss = Array.zeroCreate<BracketPair[]> bss.Count
        for lineNo = 0 to bss.Count-1 do
            let bs = bss[lineNo]
            let ps = Array.zeroCreate<BracketPair> bs.Count
            pss[lineNo] <- ps
            for j=0 to bs.Count-1 do
                let b = bs[j]
                match b.kind with
                | OpAnRec | OpArr  | OpRect  | OpCurly | OpRound  ->
                    let p = {line=lineNo; from=b.from; till = b.from + getBLen b.kind; kind=b.kind;  nestingDepth=stack.Count; other=None}
                    ps[j] <- p
                    stack.Push p
                | ClAnRec | ClArr  | ClRect  | ClCurly | ClRound  ->
                    if stack.Count = 0 then //error this closing was never opened
                        let p = {line=lineNo; from=b.from; till = b.from + getBLen b.kind; kind=b.kind;  nestingDepth=stack.Count; other=None}
                        ps[j] <- p
                    else
                        let prev = stack.Peek()
                        let isCorrectClosing = // is the correct closing bracket
                            match b.kind with
                            | ClAnRec -> prev.kind = OpAnRec
                            | ClArr   -> prev.kind = OpArr
                            | ClRect  -> prev.kind = OpRect
                            | ClCurly -> prev.kind = OpCurly
                            | ClRound -> prev.kind = OpRound
                            | OpAnRec | OpArr  | OpRect  | OpCurly | OpRound  -> false
                        if isCorrectClosing then
                            let other = stack.Pop()
                            let this = {line=lineNo; from=b.from; till = b.from + getBLen b.kind; kind=b.kind; nestingDepth=stack.Count; other=Some other}
                            other.other <- Some this
                            ps[j] <- this
                        else
                            let p = {line=lineNo; from=b.from; till = b.from + getBLen b.kind; kind=b.kind; nestingDepth=stack.Count; other=None}
                            ps[j] <- p
        pss

    let isOpening = function
        | OpAnRec | OpArr | OpRect | OpCurly | OpRound -> true
        | ClAnRec | ClArr | ClRect | ClCurly | ClRound -> false

    /// Finds the bracket pair to highlight for the caret.
    /// If the caret touches a bracket from the outside (right after a closing or right before an opening bracket)
    /// or is in the middle of a two character bracket like [| , then this pair is returned.
    /// Otherwise the innermost pair enclosing the caret is returned, it may span many lines.
    /// Unmatched brackets are ignored.
    /// Returns the opening and the closing bracket.
    let findPairAtCaret(pss: BracketPair[][], caretLine:int, caretOff:int) : (BracketPair*BracketPair) option =
        if caretLine < 1 || caretLine >= pss.Length then // this can happen when writing on last line and the code lines are not yet updated
            None
        else
            let sorted (p:BracketPair) (o:BracketPair) = if isOpening p.kind then Some(p,o) else Some(o,p)

            /// the first matched bracket on the caret line that satisfies the predicate
            let touching (isAt: BracketPair -> bool) =
                let ps = pss[caretLine]
                let rec loop i =
                    if i = ps.Length then None
                    else
                        let p = ps[i]
                        match p.other with
                        | Some o when isAt p -> sorted p o
                        | _                  -> loop (i+1)
                loop 0

            /// Searches backwards from the caret for the innermost opening bracket that is not closed before the caret.
            /// Only brackets that end at or before 'limit' are considered.
            /// A closed pair before the caret is skipped in one step by jumping to its opening bracket.
            let rec enclosing lnNo j limit =
                if j < 0 then
                    if lnNo <= 1 then None
                    else enclosing (lnNo-1) (pss[lnNo-1].Length-1) limit
                else
                    let p = pss[lnNo][j]
                    if p.till > limit then
                        enclosing lnNo (j-1) limit // after the caret, or inside a skipped pair
                    else
                        match p.other with
                        | None   -> enclosing lnNo (j-1) limit // unmatched bracket
                        | Some o ->
                            if isOpening p.kind then Some(p,o) // its closing bracket is after the caret, otherwise this pair would have been skipped
                            else enclosing o.line (pss[o.line].Length-1) o.from // jump over the closed pair

            touching (fun p -> not (isOpening p.kind) && p.till = caretOff)                             // caret right after a closing bracket
            |> Option.orElseWith (fun () -> touching (fun p -> isOpening p.kind && p.from = caretOff))  // caret right before an opening bracket
            |> Option.orElseWith (fun () -> touching (fun p -> p.from < caretOff && caretOff < p.till)) // caret in the middle of a two character bracket
            |> Option.orElseWith (fun () -> enclosing caretLine (pss[caretLine].Length-1) caretOff)


    let debugPrintBrackets(bss:ResizeArray<ResizeArray<Bracket>>, lns:CodeLineTools.CodeLines, id) :unit =

        let getBr = function
            // Opening Brackets:
            | OpAnRec -> "{|"
            | OpArr   -> "[|"
            | OpRect  -> "["
            | OpCurly -> "{"
            | OpRound -> "("
            // Closing Brackets:
            | ClAnRec -> "|}"
            | ClArr   -> "|]"
            | ClRect  -> "]"
            | ClCurly -> "}"
            | ClRound -> ")"

        let mutable k = 0
        for i=1 to bss.Count-1 do
            let bs = bss[i]
            match lns.GetLine(i,id) with
            |ValueNone   -> () // loop aborted
            |ValueSome l ->
                let mutable from = l.offStart
                for b in bs do
                    k <- k+1
                    let gapLen = b.from-from
                    if gapLen<0 then
                        eprintfn $"debugPrint: b.from{b.from} - from{from} is negative"
                    else
                        let gap = String(' ', gapLen)
                        from <- from + gapLen + getBLen b.kind
                        printf $"{gap}{getBr b.kind}"
                //printfn ""
        printfn $"Total {k} Brackets."

open ParseBrackets

type BracketHighlighter (state:InteractionState) =

    // The colors are looked up when the Actions are invoked, so that they change with the theme:
    let actErr      = new Action<VisualLineElement>(fun el -> el.TextRunProperties.SetForegroundBrush(Theme.editor.bracketError); el.TextRunProperties.SetBackgroundBrush(Theme.editor.bracketErrorBg))
    let actPair     = new Action<VisualLineElement>(fun el -> el.TextRunProperties.SetBackgroundBrush(Theme.editor.bracketPair))

    let acts =
        Theme.editor.bracketNesting
        |> Array.mapi ( fun i c ->
            if isNull c then null // the first one is null ( to keep the coloring from xshd file)
            else new Action<VisualLineElement>(fun el -> el.TextRunProperties.SetForegroundBrush(Theme.editor.bracketNesting.[i])))

    // ----------coloring on pair of matching brackets at cursor:---------------

    let transMatch = state.TransformersMatchingBrackets

    /// All bracket pairs grouped by line, and the doc change id they were parsed for.
    /// Set from a background thread.
    let mutable allPairs : option<int64 * BracketPair[][]> = None

    /// The pair currently in transMatch. Only accessed on the UI thread.
    let mutable shownPair : option<BracketPair * BracketPair> = None

    /// Redraws the two brackets of a pair from transMatch.
    /// Their offsets are adjusted for the document changes since transMatch was last updated, the same way the FastColorizer does it.
    let redrawPair (a:BracketPair, b:BracketPair) =
        let s = transMatch.Shift
        let inline shifted off = if off >= s.fromOff then off + s.amountOff else off
        let tv = state.Editor.TextArea.TextView
        tv.Redraw(RedrawSegment(shifted a.from, shifted a.till))
        tv.Redraw(RedrawSegment(shifted b.from, shifted b.till))

    /// Highlights the bracket pair at or around the caret.
    /// Does nothing if the brackets of the current code are not parsed yet, UpdateAllBrackets will call this again when done.
    /// Must be called on the UI thread, so that the caret, the document and transMatch are all in sync.
    let updateMatch () =
        match allPairs with
        | Some (id, pss) when state.IsLatest id && state.DocChangedConsequence = React -> // while the completion window is open the document changes without a new id
            let caret = state.Editor.TextArea.Caret
            let pair = ParseBrackets.findPairAtCaret(pss, caret.Line, caret.Offset)
            let isShown =
                match pair, shownPair with
                | Some (a, _), Some (p, _) -> LanguagePrimitives.PhysicalEquality a p // only the same if from the same parse result
                | None, None -> true
                | _ -> false
            if not isShown then
                shownPair |> Option.iter redrawPair // to remove the previous highlighting
                let newTrans = ResizeArray<ResizeArray<LinePartChange>>()
                match pair with
                | Some (a, b) ->
                    LineTransformers.Insert(newTrans, a.line, {from=a.from; till=a.till; act = actPair})
                    LineTransformers.Insert(newTrans, b.line, {from=b.from; till=b.till; act = actPair})
                    transMatch.Update(newTrans)
                    redrawPair (a, b)
                | None ->
                    transMatch.Update(newTrans)
                shownPair <- pair
        | _ -> ()

    let updateMatchAsync () =
        async{
            do! Async.SwitchToContext Fittings.SyncWpf.context
            updateMatch()
        } |> Async.Start

    let foundBracketsEv = new Event<int64>()

    let transAll = state.TransformersAllBrackets

    let nextAction i = acts.[i % acts.Length]

    do
        state.Editor.TextArea.Caret.PositionChanged.Add (fun _ -> updateMatchAsync())

    [<CLIEvent>]
    member _.FoundBrackets = foundBracketsEv.Publish

    member _.UpdateAllBrackets(id) =
        match ParseBrackets.findAll(state.CodeLines, id) with
        |None -> ()
        |Some bss ->
            //ParseBrackets.debugPrintBrackets(bss, state.CodeLines, id)
            let pss =  ParseBrackets.findAllPairs(bss)
            if state.IsLatest id then
                let newTrans = ResizeArray<ResizeArray<LinePartChange>>(transAll.LineCount+4)
                for lnNo = 0 to pss.Length - 1 do
                    let ps = pss[lnNo]
                    for i = 0 to ps.Length - 1 do
                        let p = ps[i]
                        let act = match p.other with |None -> actErr |Some _ -> nextAction p.nestingDepth
                        LineTransformers.Insert(newTrans, lnNo, {from=p.from; till=p.till; act= act })
                transAll.Update(newTrans)
                allPairs <- Some (id, pss)
                updateMatchAsync() // the caret may not have moved, but the brackets around it may have changed
                foundBracketsEv.Trigger(id)




