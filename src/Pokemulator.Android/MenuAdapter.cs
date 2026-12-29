using Android.Content;
using Android.Views;

namespace Pokemulator.Android;

/// <summary>The lines of a menu, which are bigger on a large screen. Android's own are not.</summary>
internal sealed class MenuAdapter(Context context, string[] labels) : ArrayAdapter<string>(context, 0, labels)
{
    public override View GetView(int position, View? convertView, ViewGroup parent)
    {
        if (convertView is not TextView line)
        {
            line = Ui.Label(Context, "", 16);
            line.SetPadding(Context.Dp(24), Context.Dp(13), Context.Dp(24), Context.Dp(13));
        }
        line.Text = GetItem(position);
        return line;
    }
}
