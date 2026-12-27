using System;
using System.Collections.Generic;
using System.Linq;

namespace QuasiTrade.Tests
{
    internal static partial class Program
    {
        private static void SelectionFillsAndRefusesMore()
        {
            var items = new TradeSelection<string>(5, 4);
            for (int i = 0; i < 20; i++) Check(items.Add(string.Intern("item" + i), 1), "no room for " + i);
            Check(!items.Add("one more", 1), "took a 21st");
            Check(!items.Add("item3", 1), "took the same item twice");
            Check(items.Remove("item3") && !items.Contains("item3"), "still there");
            Check(items.Add("new", 1) && items.CellOf("new") == 3, "should fill the gap");

            string one = new string('x', 3), same = new string('x', 3); // equal, but two different stacks
            items = new TradeSelection<string>(5, 4);
            Check(items.Add(one, 1) && !items.Contains(same) && items.Add(same, 1), "mixed up two equal stacks");
            Check(items.Items.Count == 2 && items.Remove(same) && items.Contains(one), "removed the wrong one");
        }

        private static void SelectionKeepsWideItemsOnOneRow()
        {
            var items = new TradeSelection<string>(5, 2);
            Check(items.Add("rifle", 2) && items.Add("shotgun", 2) && items.Add("launcher", 2), "no room");
            Check(items.CellOf("launcher") == 5, "split over two rows");
            Check(items.Add("ammo", 1) && items.CellOf("ammo") == 4, "didn't use the gap");
            Check(items.UsedCells == 7 && items.Items.Count == 4, "counted wrong");
        }

        private static void SelectionSwapsPlaces()
        {
            var items = new TradeSelection<string>(5, 2);
            items.Add("a", 1);
            items.Add("b", 1);
            items.Add("rifle", 2);
            Check(items.Move("b", 0) && items.CellOf("a") == 1, "didn't swap");
            Check(items.Move("rifle", 0) && items.CellOf("rifle") == 0, "wide item didn't move");
            Check(items.CellOf("b") == 2 && items.CellOf("a") == 3, "others should take its place");
            Check(items.Move("a", 9) && items.CellOf("a") == 9, "didn't move to an empty cell");
            Check(items.Move("rifle", 9) && items.CellOf("rifle") == 8, "should fit at the end of the row");
            Check(items.Items.Count == 3 && items.UsedCells == 4, "lost something");
        }

        private static void SelectionNeverLosesItems()
        {
            var random = new Random(5);
            for (int round = 0; round < 500; round++)
            {
                var items = new TradeSelection<string>(5, 4);
                var widths = new Dictionary<string, int>();
                for (int i = 0; i < 14; i++)
                {
                    int width = random.Next(1, 3);
                    if (items.Add("i" + i, width)) widths["i" + i] = width;
                }
                for (int step = 0; step < 40; step++)
                {
                    items.Move(widths.Keys.ElementAt(random.Next(widths.Count)), random.Next(-1, 21));
                    Check(items.Items.Count == widths.Count && items.UsedCells == widths.Values.Sum(), "lost an item");
                    foreach (var entry in widths)
                        Check(items.CellOf(entry.Key) % 5 + entry.Value <= 5, "split over two rows");
                }
            }
        }

        private static void TurnFollowsOffersAndAccepts()
        {
            Check(TradeTurn.IsOurs(false, false, true, true), "nobody offered: ours");
            Check(TradeTurn.IsOurs(false, false, true, false), "we offer nothing: ours");
            Check(!TradeTurn.IsOurs(false, false, false, true), "they offer nothing: theirs");
            Check(TradeTurn.IsOurs(false, false, false, false), "both offered: ours to accept");
            Check(TradeTurn.IsOurs(false, true, false, false), "they accepted: ours");
            Check(!TradeTurn.IsOurs(true, false, false, false), "we accepted: theirs");
        }
    }
}
