using Android.Appwidget;
using Android.Content;
using Android.Views;
using Notes.Droid.Work;
using _Microsoft.Android.Resource.Designer;
using Object = Java.Lang.Object;

namespace Notes.Droid.Widgets;

/// <summary>
///     Chooses the group or note of a widget from the cached data. The launcher opens it when the widget is placed and when it is
///     reconfigured; the widget opens it when its group or note was deleted.
/// </summary>
public abstract class WidgetConfigureActivityBase : Activity
{
    private int          widgetId = AppWidgetManager.InvalidAppwidgetId;
    private List<Choice> choices  = [];

    protected abstract int TitleId { get; }

    protected abstract int EmptyTextId { get; }

    /// <summary>
    ///     The groups or notes to choose from, in the app's order.
    /// </summary>
    protected abstract IEnumerable<Choice> GetChoices(WidgetResponse data);

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        // Backing out leaves a new widget unplaced
        widgetId = Intent?.GetIntExtra(AppWidgetManager.ExtraAppwidgetId, AppWidgetManager.InvalidAppwidgetId) ?? AppWidgetManager.InvalidAppwidgetId;
        SetResult(Result.Canceled, CreateResult());
        if (widgetId == AppWidgetManager.InvalidAppwidgetId)
        {
            Finish();
            return;
        }

        SetContentView(ResourceConstant.Layout.activity_widget_configure);
        FindViewById(ResourceConstant.Id.configure_root)!.SetOnApplyWindowInsetsListener(new InsetsListener());
        FindViewById<TextView>(ResourceConstant.Id.configure_title)!.SetText(TitleId);
        FindViewById<Button>(ResourceConstant.Id.configure_open_app)!.Click += (_, _) => OpenApp();

        var list = FindViewById<ListView>(ResourceConstant.Id.configure_list)!;
        list.ChoiceMode =  ChoiceMode.Single;
        list.ItemClick  += (_, e) => _ = ChooseAsync(choices[e.Position].Id);

        _ = LoadAsync(list);
    }

    private async Task LoadAsync(ListView list)
    {
        var settings = new AppSettings(this);
        var cache    = await Task.Run(() => WidgetCache.ReadAsync(this));
        var signedIn = settings.HasDeviceToken && cache is not null;

        choices = signedIn
                      ? GetChoices(cache!.Data).ToList()
                      : [];

        list.Adapter = new ChoiceAdapter(this, choices);

        var empty = FindViewById<TextView>(ResourceConstant.Id.configure_empty)!;
        empty.SetText(signedIn
                          ? EmptyTextId
                          : ResourceConstant.String.configure_signed_out);

        list.EmptyView = FindViewById(ResourceConstant.Id.configure_empty_view);

        // Reconfiguring shows the current choice
        if (settings.GetWidgetTarget(widgetId) is {} current && choices.FindIndex(c => c.Id == current) is var index and >= 0)
        {
            list.SetItemChecked(index, true);
            list.SetSelection(index);
        }
    }

    private async Task ChooseAsync(Guid id)
    {
        new AppSettings(this).SetWidgetTarget(widgetId, id);

        // Off the UI thread, because the notes can be long
        await Task.Run(() => WidgetRenderer.UpdateAllAsync(this));
        WidgetScheduler.Update(this);
        SetResult(Result.Ok, CreateResult());
        Finish();
    }

    private void OpenApp()
    {
        StartActivity(new Intent(this, typeof(MainActivity)).AddFlags(ActivityFlags.NewTask));
        Finish();
    }

    private Intent CreateResult()
        => new Intent().PutExtra(AppWidgetManager.ExtraAppwidgetId, widgetId)!;

    #region Nested types
    protected sealed record Choice(Guid Id, string Title, string? Subtitle);

    private sealed class ChoiceAdapter(Activity activity, List<Choice> choices) : BaseAdapter<Choice>
    {
        public override int Count => choices.Count;

        // A row without a subtitle uses the one-line layout, which centres its title
        public override int ViewTypeCount => 2;

        public override Choice this[int position] => choices[position];

        public override long GetItemId(int position)
            => position;

        public override int GetItemViewType(int position)
            => string.IsNullOrEmpty(choices[position].Subtitle)
                   ? 0
                   : 1;

        public override View GetView(int position, View? convertView, ViewGroup? parent)
        {
            var choice      = choices[position];
            var hasSubtitle = GetItemViewType(position) == 1;
            var view = convertView
                    ?? CreateRow(hasSubtitle
                                     ? Android.Resource.Layout.SimpleListItemActivated2
                                     : Android.Resource.Layout.SimpleListItemActivated1,
                                 parent);

            view.FindViewById<TextView>(Android.Resource.Id.Text1)!.Text = choice.Title;
            if (hasSubtitle)
                view.FindViewById<TextView>(Android.Resource.Id.Text2)!.Text = choice.Subtitle;

            return view;
        }

        private View CreateRow(int layoutId, ViewGroup? parent)
        {
            var view = activity.LayoutInflater.Inflate(layoutId, parent, false)!;
            view.SetBackgroundResource(ResourceConstant.Drawable.configure_choice);
            return view;
        }
    }

    private sealed class InsetsListener : Object, View.IOnApplyWindowInsetsListener
    {
        public WindowInsets OnApplyWindowInsets(View view, WindowInsets insets)
        {
            var bars = insets.GetInsets(WindowInsets.Type.SystemBars() | WindowInsets.Type.DisplayCutout());
            view.SetPadding(bars.Left, bars.Top, bars.Right, bars.Bottom);
            return WindowInsets.Consumed!;
        }
    }
    #endregion
}