using Android.Appwidget;
using Android.Content;
using Android.Content.Res;
using Android.Graphics;
using Android.OS;
using Android.Text;
using Android.Text.Style;
using Android.Util;
using Android.Views;
using Java.Lang;
using Java.Util;
using Notes.Droid.Formatting;
using _Microsoft.Android.Resource.Designer;
using Enum = System.Enum;
using Exception = System.Exception;
using Math = System.Math;
using Object = Java.Lang.Object;

namespace Notes.Droid.Widgets;

/// <summary>
///     The three kinds of widget.
/// </summary>
public enum WidgetKind
{
    All,
    Group,
    Note
}

/// <summary>
///     Builds the widgets' views from the cache. Never touches the network.
/// </summary>
public static class WidgetRenderer
{
    // The stable id of the "more in the app" row
    private const long MoreId = long.MinValue;

    // What a separator's paragraphs hold (a zero-width space)
    private const char SeparatorMark = '​';

    // A widget's width until the launcher reports it, in dp: the smallest one it can be placed with
    private const int DefaultWidth = 180;

    // The font of the widgets' layouts, whose characters are all equally wide. The launcher draws only the system's fonts, so it can't be the SPA's.
    private const string Font = "monospace";

    // Where a code block's tint goes
    private enum BlockTint
    {
        // A band across the text's whole width, like a separator's line: a card's text
        Band,

        // Behind its characters, like inline code: a checklist entry, whose box and indentation a band would cover
        Characters,

        // None: the Single note widget tints a text's block rows instead
        None
    }

    #region Content caps
    /// <summary>
    ///     How many notes the cards show, and how much of each. The SPA's card view shows as much of a note as fits in its card, so the widgets show its start there,
    ///     and whole notes in the continuous view.
    /// </summary>
    private sealed record CardLimits(int Cards, int Lines, int Chars)
    {
        public static readonly CardLimits Card       = new(100, 15, 600);
        public static readonly CardLimits Continuous = new(int.MaxValue, int.MaxValue, int.MaxValue);
    }

    // The bytes the rows of all widgets may take together. Android hands each update to the launcher in one piece, through a buffer of about 500 KB that all updates
    // on their way share. When one doesn't fit, the launcher gets no more updates of any widget until the home screen is opened again.
    private const int MaxWeight = 400_000;

    // What a row takes in a list besides its views
    private const int RowWeight = 60;

    // A row that would be cut to fewer characters than this isn't shown
    private const int MinCutChars = 200;

    // Each link takes a view or more of its own, which weighs more than its text. Those past the limit are shown, but open the note.
    private const int MaxLinkViews = 200;

    // About what a row and a cell of a table with borders take, and the part of a widget's room that such tables may use: the rest is for the texts, which weigh much less.
    // Tables beyond it are drawn as text.
    private const int    TableRowWeight  = 600;
    private const int    TableCellWeight = 250;
    private const double TableShare      = 0.75;
    #endregion

    #region Colours
    // The SPA's Vuetify themes: the app bar is the primary colour, the widget body the surface colour
    // Separator is the line a note's text draws and Code the tint behind code, as in the SPA. TableLine is between the cells of a grid, TableRowLine between rows without one,
    // TableAcross a line that was typed, and TableHeader the background with the tint, because the lines are behind the cells.
    private sealed record Palette
    (
        Color Header,
        Color HeaderText,
        Color Background,
        Color Text,
        Color Muted,
        Color Separator,
        Color Code,
        Color Error,
        Color TableLine,
        Color TableRowLine,
        Color TableAcross,
        Color TableHeader
    );

    private static readonly Palette Light = new(Color.ParseColor("#1867C0"),
                                                Color.White,
                                                Color.White,
                                                Color.ParseColor("#DE000000"),
                                                Color.ParseColor("#99000000"),
                                                Color.ParseColor("#61000000"),
                                                Color.ParseColor("#0F000000"),
                                                Color.ParseColor("#B00020"),
                                                Color.ParseColor("#42000000"),
                                                Color.ParseColor("#1F000000"),
                                                Color.ParseColor("#80000000"),
                                                Color.ParseColor("#F0F0F0"));

    private static readonly Palette Dark = new(Color.ParseColor("#2196F3"),
                                               Color.White,
                                               Color.ParseColor("#212121"),
                                               Color.White,
                                               Color.ParseColor("#99FFFFFF"),
                                               Color.ParseColor("#61FFFFFF"),
                                               Color.ParseColor("#0FFFFFFF"),
                                               Color.ParseColor("#CF6679"),
                                               Color.ParseColor("#42FFFFFF"),
                                               Color.ParseColor("#1FFFFFFF"),
                                               Color.ParseColor("#80FFFFFF"),
                                               Color.ParseColor("#2E2E2E"));

    /// <summary>
    ///     The app's theme once the SPA reported one; until then the launcher picks the system's day or night colours.
    /// </summary>
    private sealed class Colors(bool? isDark, bool isSystemDark)
    {
        // For colours inside spans, which can't follow the launcher's night mode
        public bool IsDark => isDark ?? isSystemDark;

        public Palette Current
            => IsDark
                   ? Dark
                   : Light;

        public void Set(RemoteViews views, int viewId, string method, Func<Palette, Color> pick)
        {
            if (isDark is {} dark)
                views.SetInt(viewId,
                             method,
                             pick(dark
                                      ? Dark
                                      : Light)
                                .ToArgb());
            else
                views.SetColorInt(viewId, method, pick(Light).ToArgb(), pick(Dark).ToArgb());
        }
    }
    #endregion

    #region Updates
    // One update at a time: Android asks for several at once, one for each kind of widget
    private static readonly SemaphoreSlim Gate = new(1, 1);

    // The number of the last request, and of the last one that was there when the last finished update started
    private static int lastRequest;
    private static int lastDone;

    /// <summary>
    ///     Renders every placed widget. All of them, because they share the room of an update. Requests that come while an update runs are done together by the next one.
    /// </summary>
    public static async Task UpdateAllAsync(Context context)
    {
        var request = Interlocked.Increment(ref lastRequest);
        await Gate.WaitAsync();
        try
        {
            if (lastDone >= request)
                return;

            var started = Volatile.Read(ref lastRequest);
            await RenderAllAsync(context);
            lastDone = started;
        }
        finally
        {
            Gate.Release();
        }
    }

    private static async Task RenderAllAsync(Context context)
    {
        var manager = AppWidgetManager.GetInstance(context)!;
        var widgets = Enum.GetValues<WidgetKind>()
                          .SelectMany(kind => (manager.GetAppWidgetIds(GetProvider(context, kind)) ?? []).Select(id => (Kind: kind, Id: id)))
                          .ToList();

        if (widgets.Count == 0)
            return;

        var cache    = await WidgetCache.ReadAsync(context);
        var settings = new AppSettings(context);
        var render = new Render(context,
                                GetLocalizedContext(context, settings),
                                settings,
                                new(settings.IsDarkTheme, settings.IsDark(context)),
                                settings.HasDeviceToken
                                    ? cache?.Data
                                    : null);

        // First each is built as if it had all the room, which is nearly always enough for all of them
        var built = new List<(WidgetKind Kind, int Id, RemoteViews Views, int Weight)>();
        foreach (var (kind, id) in widgets)
            try
            {
                var (views, weight) = render.Build(kind, id, MaxWeight);
                built.Add((kind, id, views, weight));
            }
            catch (Exception e)
            {
                LogFailure(id, e);
            }

        // From the smallest on, each may take its share of what those before it left. When all fit, none is larger than its share.
        var room = MaxWeight;
        var left = built.Count;
        foreach (var (kind, id, fullViews, fullWeight) in built.OrderBy(widget => widget.Weight))
            try
            {
                var share = room / left--;
                var (views, weight) = fullWeight <= share
                                          ? (fullViews, fullWeight)
                                          : render.Build(kind, id, share);

                room -= weight;
                manager.UpdateAppWidget(id, views);
            }
            catch (Exception e)
            {
                LogFailure(id, e);
            }

        static void LogFailure(int widgetId, Exception e)
            => Log.Error(MainActivity.LogTag, $"Widget {widgetId} wasn't updated: {e}");
    }

    public static ComponentName GetProvider(Context context, WidgetKind kind)
        => new(context,
               Class.FromType(kind switch
               {
                   WidgetKind.All   => typeof(AllNotesWidget),
                   WidgetKind.Group => typeof(GroupWidget),
                   _                => typeof(SingleNoteWidget)
               }));

    /// <summary>
    ///     Launchers resolve resources in the system's language, so every text is set from the app's language here.
    /// </summary>
    private static Context GetLocalizedContext(Context context, AppSettings settings)
    {
        if (settings.Locale is not {} locale)
            return context;

        var configuration = new Configuration(context.Resources!.Configuration);
        configuration.SetLocale(Locale.ForLanguageTag(locale));
        return context.CreateConfigurationContext(configuration)!;
    }
    #endregion

    #region Rendering
    private sealed class Render(Context context, Context localized, AppSettings settings, Colors colors, WidgetResponse? data)
    {
        private readonly int indent = Dip(context, 16);

        // Measures the checklist boxes and how many characters fit on a line, at the size of the text they are in
        private readonly TextPaint textPaint = CreateTextPaint(context);

        // A separator line in a card's text, and the space above and below it
        private readonly int separatorLine  = Dip(context, 1);
        private readonly int separatorSpace = Dip(context, 8);

        // A table's lines, the space on each side of its cells' texts, and the space above and below it
        private readonly int tableLine  = context.Resources!.GetDimensionPixelSize(ResourceConstant.Dimension.widget_table_line);
        private readonly int tableSide  = context.Resources!.GetDimensionPixelSize(ResourceConstant.Dimension.widget_table_cell_horizontal);
        private readonly int tableTop   = context.Resources!.GetDimensionPixelSize(ResourceConstant.Dimension.widget_table_cell_vertical);
        private readonly int tableSpace = Dip(context, 3);

        // How calculations and wrong links are shown
        private readonly ResolveTexts texts = GetTexts(localized);

        private readonly CardLimits limits = settings.IsContinuousView
                                                 ? CardLimits.Continuous
                                                 : CardLimits.Card;

        // What every row weighs when it is measured alone, but not in a list
        private readonly int emptyWeight = GetParcelSize(new(context.PackageName, ResourceConstant.Layout.widget_line));

        // The views the links of the widget being built took so far, and the bytes left for its rows
        private int linkViews;
        private int room;

        // The bytes left for tables with borders
        private int tableRoom;

        // How wide the texts of the widget being built are, in pixels
        private int textWidth;

        private float CharWidth => textPaint.MeasureText("0");

        // In characters
        private float TickWidth => textPaint.MeasureText("☐") / CharWidth;

        private static TextPaint CreateTextPaint(Context context)
        {
            var paint = new TextPaint(PaintFlags.AntiAlias) { TextSize = context.Resources!.GetDimension(ResourceConstant.Dimension.widget_text_size) };
            paint.SetTypeface(Typeface.Create(Font, TypefaceStyle.Normal));
            return paint;
        }

        /// <param name="maxWeight">The bytes the widget's rows may take.</param>
        /// <returns>The widget, and the bytes its rows take.</returns>
        public (RemoteViews Views, int Weight) Build(WidgetKind kind, int widgetId, int maxWeight)
        {
            linkViews = 0;
            room      = maxWeight;
            tableRoom = (int) (maxWeight * TableShare);
            textWidth = GetTextWidth(kind, widgetId);
            var views = new RemoteViews(context.PackageName, ResourceConstant.Layout.widget);
            colors.Set(views, Android.Resource.Id.Background, "setBackgroundColor", p => p.Background);
            colors.Set(views, ResourceConstant.Id.widget_header, "setBackgroundColor", p => p.Header);
            colors.Set(views, ResourceConstant.Id.widget_title, "setTextColor", p => p.HeaderText);
            colors.Set(views, ResourceConstant.Id.widget_message, "setTextColor", p => p.Muted);
            views.SetContentDescription(ResourceConstant.Id.widget_refresh, localized.GetString(ResourceConstant.String.widget_refresh));
            views.SetOnClickPendingIntent(ResourceConstant.Id.widget_refresh, WidgetIntents.Refresh(context, kind, widgetId));
            views.SetEmptyView(ResourceConstant.Id.widget_list, ResourceConstant.Id.widget_message);
            views.SetPendingIntentTemplate(ResourceConstant.Id.widget_list, WidgetIntents.RowTemplate(context, widgetId));

            // Cards, lines, lines with links, separator rows and rows of tables
            var items = new RemoteViews.RemoteCollectionItems.Builder().SetHasStableIds(true)!.SetViewTypeCount(5)!;
            var title = localized.GetString(kind switch
            {
                WidgetKind.All   => ResourceConstant.String.widget_all_title,
                WidgetKind.Group => ResourceConstant.String.widget_group_label,
                _                => ResourceConstant.String.widget_note_label
            });

            var target = kind == WidgetKind.All
                             ? null
                             : settings.GetWidgetTarget(widgetId);

            if (!settings.HasDeviceToken)
            {
                // Signed out, or the server refused the token
                ShowMessage(views, ResourceConstant.String.widget_signed_out, WidgetIntents.OpenApp(context, widgetId));
                views.SetOnClickPendingIntent(ResourceConstant.Id.widget_header, WidgetIntents.OpenApp(context, widgetId));
            }
            else if (data is null)
            {
                // The first refresh hasn't finished yet
                ShowMessage(views, ResourceConstant.String.widget_loading, WidgetIntents.OpenApp(context, widgetId));
                views.SetOnClickPendingIntent(ResourceConstant.Id.widget_header, WidgetIntents.OpenApp(context, widgetId));
            }
            else
                switch (kind)
                {
                    case WidgetKind.All:
                        views.SetOnClickPendingIntent(ResourceConstant.Id.widget_header, WidgetIntents.OpenApp(context, widgetId));

                        // Notes of groups hidden from the home page stay off the All widget too
                        var hidden = data.Groups.Where(g => g.HiddenFromHome).Select(g => g.Id).ToHashSet();
                        AddCards(items, data.Notes.Where(n => n.GroupId is not {} id || !hidden.Contains(id)), null);
                        views.SetTextViewText(ResourceConstant.Id.widget_message, localized.GetString(ResourceConstant.String.widget_empty_all));
                        break;
                    case WidgetKind.Group when data.Groups.Find(g => g.Id == target) is {} group:
                        title = group.Name;
                        views.SetOnClickPendingIntent(ResourceConstant.Id.widget_header, WidgetIntents.OpenGroup(context, widgetId, group.Id));
                        AddCards(items, data.Notes.Where(n => n.GroupId == group.Id), group.Id);
                        views.SetTextViewText(ResourceConstant.Id.widget_message, localized.GetString(ResourceConstant.String.widget_empty_group));
                        break;
                    case WidgetKind.Note when data.Notes.Find(n => n.Id == target) is {} note:
                        title = GetNoteTitle(note);
                        views.SetOnClickPendingIntent(ResourceConstant.Id.widget_header, WidgetIntents.OpenNote(context, widgetId, note.Id));
                        AddRows(items, note);
                        views.SetTextViewText(ResourceConstant.Id.widget_message, localized.GetString(ResourceConstant.String.widget_empty_note));
                        break;
                    default:
                        // The group or note was deleted (or the widget never got one): choose another
                        var configure = WidgetIntents.Configure(context, kind, widgetId);
                        ShowMessage(views,
                                    kind == WidgetKind.Group
                                        ? ResourceConstant.String.widget_group_missing
                                        : ResourceConstant.String.widget_note_missing,
                                    configure);

                        views.SetOnClickPendingIntent(ResourceConstant.Id.widget_header, configure);
                        break;
                }

            views.SetTextViewText(ResourceConstant.Id.widget_title, title);
            views.SetRemoteAdapter(ResourceConstant.Id.widget_list, items.Build());
            return (views, maxWeight - room);
        }

        // As the launcher reports it for the upright phone, without the spaces of the layouts: widget_line has 16 dp on both sides, widget_card 8 around the border and 12 in it
        private int GetTextWidth(WidgetKind kind, int widgetId)
        {
            var width = AppWidgetManager.GetInstance(context)!.GetAppWidgetOptions(widgetId)?.GetInt(AppWidgetManager.OptionAppwidgetMinWidth) ?? 0;
            return Dip(context,
                       (width > 0
                            ? width
                            : DefaultWidth)
                     - (kind == WidgetKind.Note
                            ? 32
                            : 42));
        }

        // The text's runs as the widgets show them, in lines that start at the margin
        private List<FormatRun> Resolve(string text, IReadOnlyDictionary<string, double> values, int margin = 0)
            => TextFormat.Resolve(TextFormat.Parse(text), values, texts, GetLineRoom(margin), table => FitTable(table, values, margin));

        private LineRoom GetLineRoom(int margin = 0)
            => new((int) ((textWidth - margin) / CharWidth), TickWidth);

        private void ShowMessage(RemoteViews views, int message, PendingIntent click)
        {
            views.SetTextViewText(ResourceConstant.Id.widget_message, localized.GetString(message));
            views.SetOnClickPendingIntent(ResourceConstant.Id.widget_message, click);
        }

        private string GetNoteTitle(WidgetNoteData note)
            => GetHeadline(note, texts) ?? localized.GetString(ResourceConstant.String.widget_note_label)!;

        /// <summary>
        ///     Adds a row if the widget has room for it. One that is too large is made again: with its tables as text, and then with fewer characters, which makes it the last one.
        /// </summary>
        /// <param name="maxChars">How many characters the row may show.</param>
        /// <param name="create">Makes the row with at most the given number of characters, and says how many it has.</param>
        /// <returns>False when the row had no room, so the widget is full.</returns>
        private bool TryAddRow(RemoteViews.RemoteCollectionItems.Builder items, long id, int maxChars, Func<int, (RemoteViews Row, int Chars)> create)
        {
            var linkViewsBefore = linkViews;
            var tableRoomBefore = tableRoom;
            var hasTextTables   = false;
            var cut             = false;
            while (true)
            {
                var (row, chars) = create(maxChars);
                var rowWeight = GetParcelSize(row) - emptyWeight + RowWeight;
                if (rowWeight <= room)
                {
                    items.AddItem(id, row);
                    room = cut
                               ? 0
                               : room - rowWeight;

                    if (hasTextTables)
                        tableRoom = tableRoomBefore;

                    return true;
                }

                if (!hasTextTables && tableRoom < tableRoomBefore)
                {
                    linkViews     = linkViewsBefore;
                    tableRoom     = 0;
                    hasTextTables = true;
                    continue;
                }

                // A little shorter than what fits when every character weighs the same, so the next try is most often the last one
                linkViews = linkViewsBefore;
                maxChars  = (int) (0.9 * chars * room / rowWeight);
                cut       = true;
                if (maxChars < MinCutChars)
                    return false;
            }
        }

        // The bytes the views take in an update
        private static int GetParcelSize(RemoteViews views)
        {
            var parcel = Parcel.Obtain()!;
            try
            {
                views.WriteToParcel(parcel, ParcelableWriteFlags.None);
                return parcel.DataSize();
            }
            finally
            {
                parcel.Recycle();
            }
        }

        #region All and Group: note cards
        private void AddCards(RemoteViews.RemoteCollectionItems.Builder items, IEnumerable<WidgetNoteData> notes, Guid? groupId)
        {
            var count = 0;
            foreach (var note in notes)
                if (count++ == limits.Cards || !TryAddRow(items, GetStableId(note.Id), limits.Chars, maxChars => CreateCard(note, maxChars)))
                {
                    items.AddItem(MoreId, CreateMoreRow(WidgetIntents.FillInGroup(groupId)));
                    return;
                }
        }

        private (RemoteViews Row, int Chars) CreateCard(WidgetNoteData note, int maxChars)
        {
            var card = new RemoteViews(context.PackageName, ResourceConstant.Layout.widget_card);
            var (body, places) = GetCardBody(note, maxChars);

            // The border has the text's colour, as in the SPA
            colors.Set(card, ResourceConstant.Id.card_border, "setBackgroundColor", p => p.Text);
            colors.Set(card, ResourceConstant.Id.card, "setBackgroundColor", p => p.Background);
            colors.Set(card, ResourceConstant.Id.card_title, "setTextColor", p => p.Text);
            colors.Set(card, ResourceConstant.Id.card_text, "setTextColor", p => p.Text);
            colors.Set(card, ResourceConstant.Id.card_pin, "setColorFilter", p => p.Muted);
            var hasTitle = !string.IsNullOrWhiteSpace(note.Title);
            card.SetViewVisibility(ResourceConstant.Id.card_header,
                                   hasTitle || note.Pinned
                                       ? ViewStates.Visible
                                       : ViewStates.Gone);

            card.SetViewVisibility(ResourceConstant.Id.card_title,
                                   hasTitle
                                       ? ViewStates.Visible
                                       : ViewStates.Gone);

            card.SetViewVisibility(ResourceConstant.Id.card_pin,
                                   note.Pinned
                                       ? ViewStates.Visible
                                       : ViewStates.Gone);

            card.SetContentDescription(ResourceConstant.Id.card_pin, localized.GetString(ResourceConstant.String.widget_pinned));

            card.SetTextViewText(ResourceConstant.Id.card_title, note.Title);

            // The launcher reuses the views of cards that were scrolled away, so both states are set
            var hasPieces = AddPieces(card, ResourceConstant.Id.card_pieces, body, places);
            card.SetViewVisibility(ResourceConstant.Id.card_pieces,
                                   hasPieces
                                       ? ViewStates.Visible
                                       : ViewStates.Gone);

            card.SetViewVisibility(ResourceConstant.Id.card_text,
                                   hasPieces
                                       ? ViewStates.Gone
                                       : ViewStates.Visible);

            card.SetTextViewText(ResourceConstant.Id.card_text,
                                 hasPieces
                                     ? null
                                     : body);

            card.SetOnClickFillInIntent(ResourceConstant.Id.card, WidgetIntents.FillInNote(note.Id));
            return (card, body.Length() + places.TableChars);
        }

        // The note's text, or the start of it: at most as many lines as a card may have, and maxChars characters
        private (SpannableStringBuilder Body, Places Places) GetCardBody(WidgetNoteData note, int maxChars)
        {
            var body   = new SpannableStringBuilder();
            var places = new Places();
            var values = GetSliderDefaults(note);
            if (note.Type == NoteType.Checklist)
            {
                var lines = 0;
                foreach (var entry in GetShownEntries(note))
                {
                    var chars = body.Length() + places.TableChars;
                    if (lines >= limits.Lines || chars >= maxChars)
                    {
                        body.Append("\n…");
                        break;
                    }

                    if (body.Length() > 0)
                        body.Append("\n");

                    AppendEntry(body, entry, values, maxChars - chars, places);
                    lines += 1 + entry.Item.Text.Count(c => c == '\n');
                }
            }
            else if (AppendRuns(body,
                                TextFormat.AddHosts(TrimEnd(Resolve(note.Text ?? "", values))),
                                maxChars,
                                limits.Lines,
                                false,
                                places))
                AppendEllipsis(body);

            if (body.Length() == 0)
            {
                body.Append(localized.GetString(ResourceConstant.String.widget_note_empty));
                Mute(body, 0, body.Length());
                body.SetSpan(new StyleSpan(TypefaceStyle.Italic), 0, body.Length(), SpanTypes.ExclusiveExclusive);
            }

            return (body, places);
        }
        #endregion

        #region Single note: one row per line or entry
        private void AddRows(RemoteViews.RemoteCollectionItems.Builder items, WidgetNoteData note)
        {
            var values = GetSliderDefaults(note);
            if (note.Type == NoteType.Checklist)
            {
                foreach (var entry in GetShownEntries(note))
                    if (!TryAddRow(items, GetStableId(entry.Item.Id), int.MaxValue, maxChars => CreateEntryRow(entry, values, note.Id, maxChars)))
                    {
                        AddMoreRow();
                        return;
                    }
            }
            else if (!string.IsNullOrEmpty(note.Text))
            {
                // A format may run across lines, so the whole text is parsed before it is cut into rows
                var id = 0;
                if (!TryAddLines(TextFormat.SplitLines(TextFormat.AddHosts(TrimEnd(Resolve(note.Text, values))))))
                    AddMoreRow();

                bool TryAddLines(List<List<FormatRun>> lines)
                    => lines.TrueForAll(line => line is [{ Fitted: {} fitted }]
                                                    ? TryAddTable(items, ref id, fitted, note.Id) || TryAddLines(TextFormat.SplitLines(TableText.Draw(fitted.Table, values, texts, GetLineRoom())))
                                                    : TryAddRow(items, id++, int.MaxValue, maxChars => CreateLineRow(line, note.Id, maxChars)));
            }

            void AddMoreRow()
                => items.AddItem(MoreId, CreateMoreRow(WidgetIntents.FillInNote(note.Id)));
        }

        private (RemoteViews Row, int Chars) CreateEntryRow(VisibleEntry entry, IReadOnlyDictionary<string, double> values, Guid noteId, int maxChars)
        {
            if (TextFormat.IsSeparator(entry.Item.Text))
                return (CreateSeparatorRow(noteId), 0);

            var text   = new SpannableStringBuilder();
            var places = new Places();
            AppendEntry(text, entry, values, maxChars, places);
            return (CreateRow(text, noteId, places), text.Length() + places.TableChars);
        }

        private (RemoteViews Row, int Chars) CreateLineRow(List<FormatRun> line, Guid noteId, int maxChars)
        {
            if (line is [{ Separator: true }])
                return (CreateSeparatorRow(noteId), 0);

            // A code block's lines are whole rows, so the row is tinted rather than its text: the block then has no gaps between its rows
            var text   = new SpannableStringBuilder();
            var places = new Places();
            if (AppendRuns(text,
                           line,
                           maxChars,
                           int.MaxValue,
                           false,
                           places,
                           blockTint: BlockTint.None))
                AppendEllipsis(text);

            return (CreateRow(text, noteId, places, line.Any(run => run.Code == FormatCode.Block)), text.Length());
        }

        private RemoteViews CreateRow(SpannableStringBuilder text, Guid noteId, Places places, bool code = false)
        {
            var pieces = new RemoteViews(context.PackageName, ResourceConstant.Layout.widget_lines);
            if (AddPieces(pieces, ResourceConstant.Id.lines, text, places))
            {
                pieces.SetOnClickFillInIntent(ResourceConstant.Id.lines, WidgetIntents.FillInNote(noteId));
                return pieces;
            }

            var row = new RemoteViews(context.PackageName, ResourceConstant.Layout.widget_line);
            colors.Set(row, ResourceConstant.Id.line, "setTextColor", p => p.Text);
            if (code)
                colors.Set(row, ResourceConstant.Id.line, "setBackgroundColor", p => p.Code);

            row.SetTextViewText(ResourceConstant.Id.line, text);
            row.SetOnClickFillInIntent(ResourceConstant.Id.line, WidgetIntents.FillInNote(noteId));
            return row;
        }

        // A separator line or entry: the whole row's width at any depth, as in the cards
        private RemoteViews CreateSeparatorRow(Guid noteId)
        {
            var row = new RemoteViews(context.PackageName, ResourceConstant.Layout.widget_separator);
            colors.Set(row, ResourceConstant.Id.separator_line, "setBackgroundColor", p => p.Separator);
            row.SetOnClickFillInIntent(ResourceConstant.Id.separator_row, WidgetIntents.FillInNote(noteId));
            return row;
        }

        private RemoteViews CreateMoreRow(Intent fillIn)
        {
            var text = new SpannableStringBuilder(localized.GetString(ResourceConstant.String.widget_more));
            text.SetSpan(new StyleSpan(TypefaceStyle.Italic), 0, text.Length(), SpanTypes.ExclusiveExclusive);

            var row = new RemoteViews(context.PackageName, ResourceConstant.Layout.widget_line);
            colors.Set(row, ResourceConstant.Id.line, "setTextColor", p => p.Muted);
            row.SetTextViewText(ResourceConstant.Id.line, text);
            row.SetOnClickFillInIntent(ResourceConstant.Id.line, fillIn);
            return row;
        }
        #endregion

        #region Links and tables in a text
        /// <summary>
        ///     A link in a text: its part of the text, with the site after it, where it goes, and where its line's text starts.
        /// </summary>
        private readonly record struct LinkPlace(int Start, int End, string Address, int Margin);

        /// <summary>
        ///     A table in a text, which has a line of its own there: where that is, the texts of the rows that are shown, and where its line starts.
        /// </summary>
        private sealed record TablePlace(int Position, FittedTable Fitted, List<List<TableCellText>> Rows, int Margin)
        {
            // The box of the entry that starts with the table, and where it is
            public SpannableStringBuilder? Box { get; init; }

            public int BoxMargin { get; init; }
        }

        private readonly record struct TableCellText(SpannableStringBuilder Text, string? Address);

        /// <summary>
        ///     What a text has besides its characters, in the order it is there.
        /// </summary>
        private sealed class Places
        {
            public List<LinkPlace> Links { get; } = [];

            public List<TablePlace> Tables { get; } = [];

            // The characters in the tables' cells
            public int TableChars { get; set; }
        }

        /// <summary>
        ///     Fills the container with the text cut into pieces, because a text can't have a table in it, and only a whole view can be tapped: a line with a link opens it, a line
        ///     with several has a row for each under it, and the lines without any stay together. A tap elsewhere is the row's own.
        /// </summary>
        /// <returns>False when the text has no tables and no links, or the widget too many of them: it is then shown in one piece.</returns>
        private bool AddPieces(RemoteViews parent, int container, SpannableStringBuilder text, Places places)
        {
            // The launcher reuses the views of rows that were scrolled away
            parent.RemoveAllViews(container);
            var links = linkViews + 2 * places.Links.Count + 1 > MaxLinkViews
                            ? []
                            : places.Links;

            if (links.Count == 0 && places.Tables.Count == 0)
                return false;

            // The lines before position that aren't in a piece yet start at pending
            var plain     = text.ToString();
            var pending   = 0;
            var next      = 0;
            var nextTable = 0;
            for (var position = 0; position <= plain.Length;)
            {
                var lineEnd = plain.IndexOf('\n', position);
                if (lineEnd < 0)
                    lineEnd = plain.Length;

                var first = next;
                while (next < links.Count && links[next].Start < lineEnd)
                    next++;

                var isTable = nextTable < places.Tables.Count && places.Tables[nextTable].Position == position;
                if ((isTable || first < next) && pending < position)
                    AddPiece(text.SubSequenceFormatted(pending, position - 1)!, ResourceConstant.Layout.widget_piece, null);

                if (isTable)
                {
                    foreach (var row in CreateTableRows(places.Tables[nextTable++], 0))
                        parent.AddView(container, row);

                    pending = lineEnd + 1;
                }
                else if (first < next)
                {
                    var line    = links[first..next];
                    var address = line[0].Address;
                    if (line.TrueForAll(link => link.Address == address))
                        AddPiece(text.SubSequenceFormatted(position, lineEnd)!, ResourceConstant.Layout.widget_piece, address);
                    else
                    {
                        AddPiece(text.SubSequenceFormatted(position, lineEnd)!, ResourceConstant.Layout.widget_piece, null);
                        foreach (var link in line)
                            AddPiece(CreateLinkRow(text, link), ResourceConstant.Layout.widget_link, link.Address);
                    }

                    pending = lineEnd + 1;
                }

                position = lineEnd + 1;
            }

            if (pending <= plain.Length)
                AddPiece(text.SubSequenceFormatted(pending, plain.Length)!, ResourceConstant.Layout.widget_piece, null);

            return true;

            void AddPiece(ICharSequence content, int layout, string? address)
            {
                var piece = new RemoteViews(context.PackageName, layout);
                colors.Set(piece, ResourceConstant.Id.piece, "setTextColor", p => p.Text);
                piece.SetTextViewText(ResourceConstant.Id.piece, content);
                if (address is not null)
                    piece.SetOnClickFillInIntent(ResourceConstant.Id.piece, WidgetIntents.FillInLink(address));

                parent.AddView(container, piece);
                linkViews++;
            }
        }

        // "↗ " and the link, under the text of its line. The variation selector keeps the arrow from being drawn as an emoji.
        private static SpannableStringBuilder CreateLinkRow(SpannableStringBuilder text, LinkPlace link)
        {
            var row = new SpannableStringBuilder("↗\uFE0E ");
            row.Append(text.SubSequenceFormatted(link.Start, link.End));

            // The margin of the line it was cut from
            foreach (var margin in row.GetSpans(0, row.Length(), Class.FromType(typeof(LeadingMarginSpanStandard))) ?? [])
                row.RemoveSpan(margin);

            row.SetSpan(new LeadingMarginSpanStandard(link.Margin), 0, row.Length(), SpanTypes.ExclusiveExclusive);
            return row;
        }
        #endregion

        #region Checklists
        /// <summary>
        ///     One checklist entry: "☐ " or "☑ ", indented by its depth; a collapsed entry gets "▸ " and the number of entries it hides.
        ///     A ticked entry is struck through and muted, its coloured text included. A separator entry is only its line.
        ///     As in the app, the entry's wrapped lines and further paragraphs start under its text, not under its box.
        /// </summary>
        /// <param name="values">The note's slider defaults, which calculations use.</param>
        /// <param name="places">Gets the entry's links and tables.</param>
        private void AppendEntry(SpannableStringBuilder builder, VisibleEntry entry, IReadOnlyDictionary<string, double> values, int maxChars, Places places)
        {
            if (TextFormat.IsSeparator(entry.Item.Text))
            {
                AppendSeparator(builder);
                return;
            }

            var start     = builder.Length();
            var isChecked = entry.Item.Checked;
            var box = (isChecked
                           ? "☑ "
                           : "☐ ")
                    + (entry.Hidden > 0
                           ? "▸ "
                           : "");

            var margin     = entry.Depth * indent;
            var textMargin = margin + (int) Math.Ceiling(textPaint.MeasureText(box));
            var runs       = TextFormat.AddHosts(Resolve(entry.Item.Text, values, textMargin));

            // The box is beside the first line, and beside a table's first row when the entry starts with one
            var isTableFirst = maxChars > 0 && runs is [{ Fitted: not null }, ..];
            var table        = places.Tables.Count;
            if (!isTableFirst)
                builder.Append(box);

            var textStart = builder.Length();
            if (isChecked && !isTableFirst)
                Mute(builder, start, textStart);

            var cut = AppendRuns(builder,
                                 runs,
                                 Math.Max(maxChars, 0),
                                 int.MaxValue,
                                 isChecked,
                                 places,
                                 textMargin,
                                 BlockTint.Characters);

            if (isTableFirst)
            {
                var boxText = new SpannableStringBuilder(box);
                if (isChecked)
                    MarkChecked(boxText);

                places.Tables[table] = places.Tables[table] with
                {
                    Box = boxText,
                    BoxMargin = margin
                };
            }

            var tail = builder.Length();
            if (cut)
                AppendEllipsis(builder);

            if (entry.Hidden > 0)
                builder.Append(EndsWithBlock(builder)
                                   ? $"\n({entry.Hidden})"
                                   : $" ({entry.Hidden})");

            var end = builder.Length();
            if (isChecked && tail < end)
                Mute(builder, tail, end);

            // Only the first line starts at the box. A margin span applies to the paragraphs it touches, so the entry's first paragraph
            // (up to its first line break) and its further paragraphs get a span each
            var lineBreak = textStart;
            while (lineBreak < end && builder.CharAt(lineBreak) != '\n')
                lineBreak++;

            builder.SetSpan(new LeadingMarginSpanStandard(margin, textMargin), start, lineBreak, SpanTypes.ExclusiveExclusive);
            if (lineBreak + 1 < end)
                builder.SetSpan(new LeadingMarginSpanStandard(textMargin), lineBreak + 1, end, SpanTypes.ExclusiveExclusive);

            if (isChecked)
                builder.SetSpan(new StrikethroughSpan(), start, end, SpanTypes.ExclusiveExclusive);
        }

        private void Mute(SpannableStringBuilder builder, int start, int end)
            => builder.SetSpan(new ForegroundColorSpan(colors.Current.Muted), start, end, SpanTypes.ExclusiveExclusive);

        private void MarkChecked(SpannableStringBuilder builder)
        {
            Mute(builder, 0, builder.Length());
            builder.SetSpan(new StrikethroughSpan(), 0, builder.Length(), SpanTypes.ExclusiveExclusive);
        }
        #endregion

        #region Tables
        // The table with borders, unless those before it left too little room for its cells. The cells are counted before anything is done with them, because a table can have
        // tens of thousands.
        private FittedTable? FitTable(FormatTable table, IReadOnlyDictionary<string, double> values, int margin)
        {
            var weight = table.Rows.Count * (TableRowWeight + (long) TableCellWeight * table.Rows.Max(row => row.Cells.Count));
            if (weight > tableRoom)
                return null;

            tableRoom -= (int) weight;

            // A grid has a line before its first column too. Without one the first and the last column have no space at the sides, so their texts start and end where the note's do.
            var width = textWidth
                      - margin
                      + table.Options.Look switch
                        {
                            TableLook.Grid => -tableLine,
                            TableLook.Rows => 2 * tableSide,
                            _              => 0
                        };

            if (HasSideLine(table))
                width -= tableLine;

            return FittedTable.Create(table, values, texts, new(width / CharWidth, GetTableGap(table) / CharWidth, TickWidth));
        }

        // A pixel more than the space and the line, so a width that was rounded down cuts no text
        private int GetTableGap(FormatTable table)
            => 2 * tableSide
             + 1
             + (table.Options.Look == TableLook.Grid
                    ? tableLine
                    : 0);

        // The header column's line is one of the grid's own, only darker
        private static bool HasSideLine(FormatTable table)
            => table.HeaderColumn && table.Options.Look != TableLook.Grid;

        /// <summary>
        ///     Appends a table as a line of its own, with as many of its rows as fit.
        /// </summary>
        /// <returns>How many rows and characters are shown, and whether something was cut.</returns>
        private (int Rows, int Chars, bool Cut) AppendTable
        (
            SpannableStringBuilder builder,
            FittedTable            fitted,
            int                    maxRows,
            int                    maxChars,
            bool                   muted,
            Places                 places,
            int                    margin
        )
        {
            var rows  = new List<List<TableCellText>>();
            var chars = 0;
            var cut   = false;
            foreach (var row in fitted.Rows)
            {
                if (rows.Count >= maxRows || chars >= maxChars)
                {
                    cut = true;
                    break;
                }

                var cells = new List<TableCellText>();
                foreach (var cell in row.Cells)
                {
                    var text = new SpannableStringBuilder();
                    var isCut = AppendRuns(text,
                                           cell.Runs,
                                           Math.Max(maxChars - chars, 0),
                                           int.MaxValue,
                                           muted,
                                           new());

                    if (isCut)
                        AppendEllipsis(text);

                    if (muted && text.Length() > 0)
                        text.SetSpan(new StrikethroughSpan(), 0, text.Length(), SpanTypes.ExclusiveExclusive);

                    cells.Add(new(text,
                                  isCut
                                      ? null
                                      : cell.Address));

                    chars += text.Length();
                    cut   |= isCut;
                }

                rows.Add(cells);
            }

            if (rows.Count > 0)
            {
                places.Tables.Add(new(builder.Length(), fitted, rows, margin));
                places.TableChars += chars;
                builder.Append(TextFormat.TableMark);
            }

            return (rows.Count, chars, cut);
        }

        // Adds a table to the Single note widget, a row for each of its own. False when the widget has no room for all of them.
        private bool TryAddTable(RemoteViews.RemoteCollectionItems.Builder items, ref int id, FittedTable fitted, Guid noteId)
        {
            var linkViewsBefore = linkViews;
            var places          = new Places();
            AppendTable(new(),
                        fitted,
                        int.MaxValue,
                        int.MaxValue,
                        false,
                        places,
                        0);

            var rows   = CreateTableRows(places.Tables[0], Dip(context, 16)).ToList();
            var weight = rows.Sum(row => GetParcelSize(row) - emptyWeight + RowWeight);
            if (weight > room)
            {
                linkViews = linkViewsBefore;
                return false;
            }

            room -= weight;
            foreach (var row in rows)
            {
                row.SetOnClickFillInIntent(ResourceConstant.Id.table_root, WidgetIntents.FillInNote(noteId));
                items.AddItem(id++, row);
            }

            return true;
        }

        /// <summary>
        ///     The rows of a table. The lines between the cells are the row's background, which shows in the gaps between them.
        /// </summary>
        /// <param name="side">The space before the lines of the text.</param>
        private IEnumerable<RemoteViews> CreateTableRows(TablePlace place, int side)
        {
            var fitted = place.Fitted;
            var table  = fitted.Table;
            var look   = table.Options.Look;
            var edges  = GetEdges(fitted);
            for (var index = 0; index < place.Rows.Count; index++)
            {
                var row      = fitted.Rows[index];
                var isHeader = table.Header && index == 0;
                var isLast   = index == place.Rows.Count - 1;

                // A line across takes the place of the one below the row before it
                var hasLine = (look == TableLook.Grid || isHeader || look == TableLook.Rows && !isLast) && (isLast || !fitted.Rows[index + 1].Line);

                // Between cells that are merged there is no line, so the others in the row have it each
                var continues = !isLast && row.Cells.Exists(cell => cell.Continues);

                // The views of rows in the list are reused, so everything that differs between rows is set
                var view = new RemoteViews(context.PackageName, ResourceConstant.Layout.widget_table_row);
                view.SetViewPadding(ResourceConstant.Id.table_root,
                                    side
                                  + (place.Box is null || index > 0
                                         ? place.Margin
                                         : place.BoxMargin),
                                    index == 0
                                        ? tableSpace
                                        : 0,
                                    0,
                                    isLast
                                        ? tableSpace
                                        : 0);

                if (place.Box is {} box && index == 0)
                {
                    view.SetViewVisibility(ResourceConstant.Id.table_box, ViewStates.Visible);
                    view.SetTextViewText(ResourceConstant.Id.table_box, box);
                    colors.Set(view, ResourceConstant.Id.table_box, "setTextColor", p => p.Text);
                    view.SetViewLayoutMargin(ResourceConstant.Id.table_row, (int) RemoteViewsMargin.Start, place.Margin - place.BoxMargin, (int) ComplexUnitType.Px);
                }

                colors.Set(view,
                           ResourceConstant.Id.table_row,
                           "setBackgroundColor",
                           p => look == TableLook.Grid
                                    ? p.TableLine
                                    : isHeader
                                        ? p.Separator
                                        : look == TableLook.Rows
                                            ? p.TableRowLine
                                            : row.Stripe
                                                ? p.Code
                                                : p.Background);

                view.SetViewVisibility(ResourceConstant.Id.table_across,
                                       row.Line
                                           ? ViewStates.Visible
                                           : ViewStates.Gone);

                colors.Set(view, ResourceConstant.Id.table_across, "setBackgroundColor", p => p.TableAcross);
                view.SetViewPadding(ResourceConstant.Id.table_cells,
                                    look == TableLook.Grid
                                        ? tableLine
                                        : 0,
                                    look == TableLook.Grid && index == 0
                                        ? tableLine
                                        : 0,
                                    0,
                                    hasLine && !continues
                                        ? tableLine
                                        : 0);

                view.RemoveAllViews(ResourceConstant.Id.table_cells);
                for (var cell = 0; cell < row.Cells.Count; cell++)
                    AddCell(view, row.Cells[cell], place.Rows[index][cell], isHeader, hasLine && continues);

                yield return view;
            }

            void AddCell(RemoteViews view, FittedCell cell, TableCellText text, bool isHeader, bool hasOwnLine)
            {
                var isLink = text.Address is not null && linkViews < MaxLinkViews;
                var root = isLink
                               ? ResourceConstant.Id.cell_frame
                               : ResourceConstant.Id.cell;

                var views = new RemoteViews(context.PackageName,
                                            isLink
                                                ? ResourceConstant.Layout.widget_table_link
                                                : ResourceConstant.Layout.widget_table_cell);

                views.SetTextViewText(ResourceConstant.Id.cell, text.Text);
                colors.Set(views, ResourceConstant.Id.cell, "setTextColor", p => p.Text);

                // The rows of a table with stripes have their tint behind all cells
                if (look != TableLook.Stripes || isHeader)
                    colors.Set(views,
                               ResourceConstant.Id.cell,
                               "setBackgroundColor",
                               p => look == TableLook.Grid && cell.IsHeader
                                        ? p.TableHeader
                                        : p.Background);

                if (cell.Align != TableAlign.Left)
                    views.SetInt(ResourceConstant.Id.cell,
                                 "setGravity",
                                 (int) (cell.Align == TableAlign.Right
                                            ? GravityFlags.End
                                            : GravityFlags.CenterHorizontal));

                if (table.Options.Wrap)
                    views.SetInt(ResourceConstant.Id.cell, "setMaxLines", int.MaxValue);

                var width   = edges[cell.Column + cell.Columns] - edges[cell.Column];
                var isFirst = cell.Column == 0;
                var isAtEnd = cell.Column + cell.Columns == edges.Length - 1;
                var hasSide = table.HeaderColumn && isFirst && cell.Columns == 1;
                if (look == TableLook.Grid)
                    width -= tableLine;
                else if (look == TableLook.Rows && (isFirst || isAtEnd))
                {
                    var (start, end) = (isFirst
                                            ? 0
                                            : tableSide, isAtEnd
                                                             ? 0
                                                             : tableSide);

                    width -= 2 * tableSide - start - end;
                    views.SetViewPadding(ResourceConstant.Id.cell, start, tableTop, end, tableTop);
                }

                views.SetViewLayoutWidth(root, width, (int) ComplexUnitType.Px);
                if (look != TableLook.Grid || hasSide)
                    views.SetViewLayoutMargin(root, (int) RemoteViewsMargin.End, 0, (int) ComplexUnitType.Px);

                if (hasOwnLine && !cell.Continues)
                    views.SetViewLayoutMargin(root, (int) RemoteViewsMargin.Bottom, tableLine, (int) ComplexUnitType.Px);

                if (isLink)
                {
                    views.SetOnClickFillInIntent(ResourceConstant.Id.cell, WidgetIntents.FillInLink(text.Address!));
                    linkViews++;
                }

                view.AddView(ResourceConstant.Id.table_cells, views);
                if (!hasSide)
                    return;

                var line = new RemoteViews(context.PackageName, ResourceConstant.Layout.widget_table_side);
                colors.Set(line, ResourceConstant.Id.table_side, "setBackgroundColor", p => p.Separator);
                view.AddView(ResourceConstant.Id.table_cells, line);
            }
        }

        // Where the columns start, and the last one ends, in pixels
        private int[] GetEdges(FittedTable fitted)
        {
            var edges = new int[fitted.Widths.Count + 1];
            var end   = 0d;
            for (var column = 0; column < fitted.Widths.Count; column++)
            {
                end               += fitted.Widths[column] * CharWidth;
                edges[column + 1] =  (int) Math.Round(end);
            }

            return edges;
        }
        #endregion

        #region Formatted text
        /// <summary>
        ///     Appends formatted text, cut after <paramref name="maxLines" /> lines or <paramref name="maxChars" /> shown characters.
        ///     Muted text gets the muted colour, and its coloured runs the muted colour's alpha, so no two colour spans overlap.
        ///     A link's site is never cut: when it doesn't fit, it is left out, and the link can't be tapped.
        /// </summary>
        /// <param name="places">Gets the links that are shown whole, and the tables.</param>
        /// <param name="margin">Where the text's lines start, for the rows of its links and for its tables.</param>
        /// <returns>Whether the text was cut.</returns>
        private bool AppendRuns
        (
            SpannableStringBuilder builder,
            IEnumerable<FormatRun> runs,
            int                    maxChars,
            int                    maxLines,
            bool                   muted,
            Places                 places,
            int                    margin    = 0,
            BlockTint              blockTint = BlockTint.Band
        )
        {
            var chars = 0;
            var lines = 1;

            // The link of the last runs, and where it starts
            string? link      = null;
            var     linkStart = 0;

            void EndLink()
            {
                if (link is not null)
                    places.Links.Add(new(linkStart, builder.Length(), link, margin));

                link = null;
            }

            foreach (var run in runs)
            {
                if (run.Link != link)
                {
                    EndLink();
                    link      = run.Link;
                    linkStart = builder.Length();
                }

                if (run.Separator)
                {
                    AppendSeparator(builder);
                    continue;
                }

                if (run.Fitted is {} fitted)
                {
                    var table = AppendTable(builder,
                                            fitted,
                                            maxLines - lines + 1,
                                            maxChars - chars,
                                            muted,
                                            places,
                                            margin);

                    if (table.Cut)
                        return true;

                    lines += table.Rows - 1;
                    chars += table.Chars;
                    continue;
                }

                var length = run.Text.Length;
                var cut    = false;
                for (var i = 0; i < run.Text.Length; i++)
                    if (run.Text[i] == '\n' && ++lines > maxLines)
                    {
                        length = i;
                        cut    = true;
                        break;
                    }

                if (chars + length > maxChars)
                {
                    length = run.Host
                                 ? 0
                                 : maxChars - chars;

                    cut = true;
                }

                AppendRun(builder, run, run.Text[..length], muted, blockTint);
                chars += length;
                if (cut)
                    return true;
            }

            EndLink();
            return false;
        }

        private void AppendRun(SpannableStringBuilder builder, FormatRun run, string text, bool muted, BlockTint blockTint)
        {
            if (text.Length == 0)
                return;

            var start = builder.Length();
            builder.Append(text);
            var end = builder.Length();

            void Set(Object span)
                => builder.SetSpan(span, start, end, SpanTypes.ExclusiveExclusive);

            if (run is { Bold: true, Italic: true })
                Set(new StyleSpan(TypefaceStyle.BoldItalic));
            else if (run.Bold)
                Set(new StyleSpan(TypefaceStyle.Bold));
            else if (run.Italic)
                Set(new StyleSpan(TypefaceStyle.Italic));

            if (run.Underline || run is { Link: not null, Host: false })
                Set(new UnderlineSpan());

            // A link is blue unless it has a colour of its own, as in the SPA, and the site after it is muted
            var colorName = run.Color
                         ?? (run is { Link: not null, Host: false }
                                 ? "blue"
                                 : null);

            if (run.Mismatch)
                Set(new StyleSpan(TypefaceStyle.Italic));

            if (colorName is {} name)
            {
                var (light, dark) = TextFormat.Colors[name];
                var color = Color.ParseColor(colors.IsDark
                                                 ? dark
                                                 : light);

                Set(new ForegroundColorSpan(muted
                                                ? new(color.R, color.G, color.B, colors.Current.Muted.A)
                                                : color));
            }
            else if (muted || run.Host)
                Set(new ForegroundColorSpan(colors.Current.Muted));
            else if (run.Mismatch)
                Set(new ForegroundColorSpan(colors.Current.Error));

            if (run.Stretch is {} stretch)
                Set(new ScaleXSpan((float) stretch));

            if (run.Size is {} size && size != 1)
                Set(new RelativeSizeSpan(TextFormat.Sizes[size]));

            // Each level is shifted by its own size, then made smaller, as the SPA does
            foreach (var script in run.Scripts)
            {
                Set(script == FormatScript.Power
                        ? new SuperscriptSpan()
                        : new SubscriptSpan());

                Set(new RelativeSizeSpan(TextFormat.ScriptSize));
            }

            // Code is only tinted, as in the SPA: all text has its font
            if (run.Code == FormatCode.None)
                return;

            if (run.Code == FormatCode.Inline || blockTint == BlockTint.Characters)
                Set(new BackgroundColorSpan(colors.Current.Code));
            else if (blockTint == BlockTint.Band)
                Set(new LineBackgroundSpanStandard(colors.Current.Code));
        }

        /// <summary>
        ///     A separator line on a line of its own. RemoteViews keep only the platform's own spans, so the line is the background of a paragraph
        ///     <see cref="separatorLine" /> high, between two empty paragraphs <see cref="separatorSpace" /> high. A paragraph's background spans the text's whole width,
        ///     whatever the paragraph's indentation. The separator ends without a line break: a separator run's line break is in the next run.
        /// </summary>
        private void AppendSeparator(SpannableStringBuilder builder)
        {
            if (builder.Length() > 0 && builder.CharAt(builder.Length() - 1) != '\n')
                builder.Append("\n");

            var start = builder.Length();
            AppendSeparatorParagraph(builder, separatorSpace, null);
            builder.Append("\n");
            AppendSeparatorParagraph(builder, separatorLine, colors.Current.Separator);
            builder.Append("\n");
            AppendSeparatorParagraph(builder, separatorSpace, null);

            // Tiny text, so the font's own padding at the start or the end of a card's text doesn't make the separator taller
            builder.SetSpan(new RelativeSizeSpan(0.1f), start, builder.Length(), SpanTypes.ExclusiveExclusive);
        }

        // A paragraph of the given height that holds only a zero-width space
        private static void AppendSeparatorParagraph(SpannableStringBuilder builder, int height, Color? background)
        {
            var start = builder.Length();
            builder.Append(SeparatorMark);
            builder.SetSpan(new LineHeightSpanStandard(height), start, builder.Length(), SpanTypes.ExclusiveExclusive);
            if (background is {} color)
                builder.SetSpan(new LineBackgroundSpanStandard(color), start, builder.Length(), SpanTypes.ExclusiveExclusive);
        }

        // "…" after text that was cut: after a separator or a table, on a line of its own
        private static void AppendEllipsis(SpannableStringBuilder builder)
            => builder.Append(EndsWithBlock(builder)
                                  ? "\n…"
                                  : "…");

        private static bool EndsWithBlock(SpannableStringBuilder builder)
            => builder.Length() > 0 && builder.CharAt(builder.Length() - 1) is SeparatorMark or TextFormat.TableMark;

        // The runs without the white space at their end
        private static List<FormatRun> TrimEnd(List<FormatRun> runs)
        {
            while (runs.Count > 0)
            {
                var trimmed = runs[^1].Text.TrimEnd();
                if (trimmed.Length > 0)
                {
                    runs[^1] = runs[^1] with { Text = trimmed };
                    break;
                }

                runs.RemoveAt(runs.Count - 1);
            }

            return runs;
        }
        #endregion
    }

    /// <summary>
    ///     The separators and texts for <see cref="TextFormat.Resolve" />, in the context's language.
    /// </summary>
    public static ResolveTexts GetTexts(Context localized)
        => new(localized.GetString(ResourceConstant.String.widget_decimal_separator)!,
               localized.GetString(ResourceConstant.String.widget_group_separator)!,
               localized.GetString(ResourceConstant.String.widget_calc_error)!,
               localized.GetString(ResourceConstant.String.widget_link_error)!);

    /// <summary>
    ///     What names a note: its title, else its first line or entry as shown, without format tags, separators and sliders; null for an empty note.
    /// </summary>
    public static string? GetHeadline(WidgetNoteData note, ResolveTexts texts)
    {
        if (!string.IsNullOrWhiteSpace(note.Title))
            return note.Title.Trim();

        var first = note.Type == NoteType.Checklist
                        ? note.Items?.FirstOrDefault(item => !TextFormat.IsSeparator(item.Text) && !TextFormat.IsSliderOnly(item.Text))?.Text
                        : note.Text;

        return first is null
                   ? null
                   : string.Concat(TextFormat.Resolve(TextFormat.Parse(first), GetSliderDefaults(note), texts).Select(run => run.Text))
                           .Split('\n')
                           .FirstOrDefault(line => !string.IsNullOrWhiteSpace(line) && !TextFormat.IsSeparator(line))
                          ?.Trim();
    }

    /// <summary>
    ///     The values the widgets calculate with: each slider's default, since a slider's value is kept only on the device that set it.
    /// </summary>
    private static Dictionary<string, double> GetSliderDefaults(WidgetNoteData note)
        => TextFormat.FindSliders(note.Type == NoteType.Checklist
                                      ? GetAllTexts(note.Items ?? [])
                                      : [note.Text ?? ""])
                     .ToDictionary(pair => pair.Key, pair => pair.Value.Value);

    // Every entry's text, collapsed ones included, parents first
    private static IEnumerable<string> GetAllTexts(List<ChecklistItemData> items)
        => items.SelectMany(item => GetAllTexts(item.Children).Prepend(item.Text));

    // The entries a widget shows: an entry that is only a slider has nothing to show
    private static IEnumerable<VisibleEntry> GetShownEntries(WidgetNoteData note)
        => GetVisibleEntries(note.Items ?? []).Where(entry => !TextFormat.IsSliderOnly(entry.Item.Text));

    private static int Dip(Context context, float value)
        => (int) TypedValue.ApplyDimension(ComplexUnitType.Dip, value, context.Resources!.DisplayMetrics);

    /// <summary>
    ///     A checklist entry the widget shows: the children of collapsed entries are hidden and counted.
    /// </summary>
    private readonly record struct VisibleEntry(ChecklistItemData Item, int Depth, int Hidden);

    private static IEnumerable<VisibleEntry> GetVisibleEntries(List<ChecklistItemData> items, int depth = 0)
    {
        foreach (var item in items)
        {
            if (item is { Collapsed: true, Children.Count: > 0 })
            {
                yield return new(item, depth, CountDescendants(item));

                continue;
            }

            yield return new(item, depth, 0);

            foreach (var child in GetVisibleEntries(item.Children, depth + 1))
                yield return child;
        }
    }

    private static int CountDescendants(ChecklistItemData item)
        => item.Children.Sum(child => 1 + CountDescendants(child));

    private static long GetStableId(Guid id)
    {
        Span<byte> bytes = stackalloc byte[16];
        id.TryWriteBytes(bytes);
        return BitConverter.ToInt64(bytes[..8]) ^ BitConverter.ToInt64(bytes[8..]);
    }
    #endregion
}