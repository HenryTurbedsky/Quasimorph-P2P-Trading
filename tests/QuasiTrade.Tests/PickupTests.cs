using System;
using System.Collections.Generic;
using System.Linq;

namespace QuasiTrade.Tests
{
    internal static partial class Program
    {
        private static Pickup SomePickup(int slot = 1, int minutes = 50, long collectedAt = 0)
        {
            return new Pickup
            {
                TradeId = "a-b", Friend = 7, Slot = slot, MinutesPlayed = minutes, CollectedAt = collectedAt,
                Gave = { new GivenStack { Stack = FullStack(1), Count = 3, Tab = 2, X = 4, Y = 5 } },
                Got = { new OfferedStack { Stack = FullStack(2), Offered = 6 } }
            };
        }

        private static void PickupSurvivesRestart()
        {
            var book = new PickupBook();
            book.Add(SomePickup());
            string text = book.ToText() + "something from a newer version\n";
            PickupBook back = PickupBook.FromText(text);
            Pickup pickup = back.In(1).Single();
            Check(pickup.Waiting && pickup.Friend == 7 && pickup.Gave[0].Count == 3 && pickup.Gave[0].Y == 5
                && pickup.Got[0].Offered == 6 && pickup.Got[0].Stack.AmmoId == "ammo", "it changed");
            Check(back.ToText() == text, "lost something");
            Check(!back.Loaded(1, 40, 1000) && back.In(1).Count == 1, "a trade nobody collected must wait");

            var random = new Random(1);
            for (int i = 0; i < 20000; i++) // a broken file must never stop the mod
            {
                char[] broken = text.ToCharArray();
                for (int j = random.Next(1, 5); j > 0; j--) broken[random.Next(broken.Length)] = (char)random.Next(32, 127);
                PickupBook.FromText(new string(broken, 0, random.Next(broken.Length + 1)));
            }
        }

        private static void PickupUntilSaved()
        {
            var book = new PickupBook();
            Pickup pickup = SomePickup();
            book.Add(pickup);
            pickup.CollectedAt = 500;
            Check(!book.Saved(1, 400) && !book.Saved(2, 600) && book.In(1).Count == 1, "forgot it before it was saved");
            // The game closed before it saved.
            Check(book.Loaded(1, 50, 400) && pickup.Waiting, "the items are lost");
            pickup.CollectedAt = 700;
            Check(book.Saved(1, 800) && book.In(1).Count == 0, "could be collected twice");

            book.Add(SomePickup(1, 50, 900));
            Check(book.Loaded(1, 60, 1000) && book.In(1).Count == 0, "the save has it, so it could be collected twice");
        }

        private static void HiddenItemsComeBack()
        {
            var hider = new HiddenItems<string>();
            var tab = new List<string> { "a", "LOCKED1", "b", "c", "LOCKED2" };
            var other = new List<string> { "d" };
            Predicate<string> locked = item => item.StartsWith("LOCKED");
            Check(!hider.Hide(new[] { other }, locked), "nothing to hide");
            Check(hider.Hide(new[] { tab, other }, locked), "didn't hide");
            Check(string.Join(",", tab) == "a,b,c", "still there: " + string.Join(",", tab));
            Check(!hider.Hide(new[] { tab }, item => true) && tab.Count == 3, "one inside another must do nothing");
            tab.Remove("b"); // used up
            tab.Add("new");
            hider.Restore();
            Check(string.Join(",", tab) == "a,LOCKED1,c,LOCKED2,new", "wrong: " + string.Join(",", tab));
            Check(other.Count == 1, "changed another tab");
            hider.Restore();
            Check(tab.Count == 5 && hider.Hide(new[] { tab }, locked), "can't hide again");
        }

        private static void PickupStaysWithItsSave()
        {
            var book = new PickupBook();
            book.Add(SomePickup(1));
            book.Add(SomePickup(2));
            Check(book.Loaded(1, 0.2, 0), "didn't notice the new game");
            Check(book.In(1).Count == 0 && book.In(2).Count == 1, "a new game got the old one's items");
        }
    }
}
