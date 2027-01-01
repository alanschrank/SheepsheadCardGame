using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Sheepshead.Core;

namespace Sheepshead.App;

/// <summary>Shared look of the read-only windows. Escape closes them.</summary>
public abstract class InfoWindow : Window
{
    protected StackPanel Body { get; } = new() { Margin = new Thickness(22, 18, 22, 18) };

    protected InfoWindow(string title, double width, double height)
    {
        (Title, Width, Height) = (title, width, height);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 14;
        Background = (Brush)Application.Current.FindResource("Felt");
        Foreground = (Brush)Application.Current.FindResource("Cream");
        Content = new ScrollViewer { Content = Body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
    }

    protected void Heading(string text) => Body.Children.Add(new TextBlock { Text = text, FontSize = 17, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 5), TextWrapping = TextWrapping.Wrap });
    protected void Paragraph(string text) => Body.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 7), LineHeight = 21 });
}

public sealed class LastHandWindow : InfoWindow
{
    public LastHandWindow(Hand h, string[] names, string summary) : base("Last hand", 640, 760)
    {
        Heading(summary);
        for (var i = 0; i < h.Tricks.Count; i++)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 10) };
            foreach (var p in h.Tricks[i].Plays)
                row.Children.Add(new StackPanel
                {
                    Margin = new Thickness(0, 0, 10, 0), Width = 84,
                    Children =
                    {
                        new CardView(p.Card, marked: p.Seat == h.TrickWinners[i], scale: 0.62) { HorizontalAlignment = HorizontalAlignment.Left },
                        new TextBlock { Text = names[p.Seat] + (h.Hides(p) ? " (down)" : p.FaceDown ? " (stand-in)" : ""), FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis },
                    },
                });
            row.Children.Add(new TextBlock { Text = $"{h.Tricks[i].Points} points", VerticalAlignment = VerticalAlignment.Center });
            Body.Children.Add(row);
        }
        var pile = h.IsLeaster ? h.Blind : h.Buried;
        Paragraph($"{(h.IsLeaster ? "Blind" : "Buried")}: {string.Join("  ", pile)} ({pile.Sum(c => c.Points)} points)");
    }
}

public sealed class RulesWindow : InfoWindow
{
    public RulesWindow() : base("Rules", 600, 720)
    {
        Heading("The cards");
        Paragraph("32 cards, sevens and up. Five players get six each; two go face down as the blind.");
        Paragraph("Trump, from the top:\nQ♣ Q♠ Q♥ Q♦  J♣ J♠ J♥ J♦  A♦ 10♦ K♦ 9♦ 8♦ 7♦");
        Paragraph("Clubs, spades and hearts are fail suits, each ranked A 10 K 9 8 7.");
        Paragraph("Points: ace 11, ten 10, king 4, queen 3, jack 2, the rest nothing. There are 120 in all.");
        Heading("Picking");
        Paragraph("Starting left of the dealer, each player may pick up the blind or pass. The picker buries two cards, whose points count for the picker's side, and plays with one partner against the other three. The buried cards lie face down beside the picker. If the settings allow it, right-click your own to look at them for a few seconds.");
        Heading("Partner: called ace");
        Paragraph("The picker calls a fail ace they don't hold, in a suit they do hold. Whoever has it is the partner, and stays secret until it is played.");
        Paragraph("When the called suit is first led, the partner must play the ace. Until then the partner may not throw it on another suit or lead a different card of that suit, and the picker must keep a card of the suit.");
        Paragraph("A picker with no card of a callable suit chooses any card to play face down in its place. It lies beside the picker until it is played, and cannot win a trick. It stays face down when played, unless the settings say to turn it up. A picker with all three fail aces calls a ten instead.");
        Heading("Partner: jack of diamonds");
        Paragraph("Whoever holds the J♦ is the partner. If the picker has it, the next jack up is called instead: J♥, then J♠, then J♣. With calling up turned off, the picker is alone, and doesn't have to say so.");
        Heading("Play");
        Paragraph("The player left of the dealer leads. Follow the suit led if you can; all trump count as one suit. Otherwise play anything. The highest trump wins, or the highest card of the suit led if nobody played trump. The winner leads next.");
        Heading("Score");
        Paragraph("The picker's side needs 61 points. A win is worth 1, with 91 or more 2, and with every trick 3. A loss costs 1, with 30 or fewer 2, and without a trick 3. Holding the other side to 2 is called no schneider, and to 3 no tricker. With double on the bump, which is normally on, the picker's side pays double for a loss.");
        Paragraph("Each opponent wins or loses that amount, the partner the same, and the picker twice as much, or four times as much when alone. Going alone, one against four, is offered after burying.");
        Heading("Cracking and blitzing (optional)");
        Paragraph("After the call, an opponent may crack to double the hand, and is then marked as such. The picker or the partner may then recrack, and any opponent may re-recrack. Each doubles the hand again. In the settings you choose whether a player who passed may make the first crack. A partner who recracks gives themselves away.");
        Paragraph("Blitzing shows a pair of black or red queens or jacks, and each pair doubles the hand. The picker blitzes when picking, before seeing the blind. A player who passes can blitz then only if the settings allow it; that does not tell which side they will be on, and it is lost if the hand is dealt again. Others blitz on their turn to crack, with or without cracking. The picker's side gets that turn only after a crack, and a player who passed only if the settings let them make the first crack, or after a recrack.");
        Heading("When everyone passes");
        Paragraph("In a leaster everyone plays alone and the fewest points win, but only for a player who took a trick. The last trick also takes the blind. The winner collects 1 from each other player.");
        Paragraph("The settings can have the hand dealt again instead, with the next one doubled. When several hands in a row are passed, each doubles the next hand again, up to ×32, or it is doubled only once, or each makes one more hand count double. Once a hand is played, the next one counts normally again, unless more doubled hands are still to come.");
        Heading("A hand with nothing in it (optional)");
        Paragraph("If the settings say so, the hand is dealt again at once when a player gets no trump and no points: nothing but sevens, eights and nines of clubs, spades and hearts. The same player deals, and the stakes stay as they are. It happens about once in 2,000 deals.");
        Heading("The computer players");
        Paragraph("The level below each name says how well that player plays. Casual goes by rules of thumb. Strong also tries out random deals that fit what it has seen. Expert tries more of them, trusts those that explain the play so far, and works out the last tricks exactly. None of them can see hidden cards. Set the levels in Settings, for each player or for all at once.");
        Heading("Playing a hand again");
        Paragraph("Replay a hand, in the Game menu, shows your last hands as they were dealt. Play one again to try something else: it never changes the scores or the history, and the hand you were in the middle of waits for you. During a replay, right-click a computer player to choose how well they play, from their next move until you go back to the game.");
        Heading("Keys");
        Paragraph("1 to 8 choose a card, Enter presses the highlighted button, Esc goes back from a pop-up, Alt+H gives a hint, Alt+L shows the last hand, Ctrl+D pins the panel with the hand's details or tucks it away, F1 opens these rules. The Game menu shows its own keys, and Alt+G opens it. Make the window larger to enlarge everything; Settings has other card designs, and can save all your choices under a name.");
        Heading("More");
        Paragraph("For more on the game and its variants, see \u201cSheepshead (card game)\u201d on Wikipedia, and pagat.com.");
    }
}
