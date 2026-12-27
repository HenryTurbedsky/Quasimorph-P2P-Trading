using System;
using System.Collections.Generic;
using System.Reflection;
using MGSC;
using SimpleJSON;
using UnityEngine;

namespace QuasiTrade
{
    /// <summary>
    /// Describes one of our items for the other player's game, and makes a new item from such a
    /// description. The new item comes from our own game's data, so what another player sends can
    /// only pick an item we know and set its wear, ammo and so on within normal limits.
    /// </summary>
    internal static class StackCodec
    {
        /// <summary>
        /// What a rebuilt item may differ in: things our game decides for itself (the stack size and
        /// durability of the difficulty), things about where it lies, and ids only used inside a save.
        /// </summary>
        private static readonly HashSet<string> MayDiffer = new HashSet<string>
        {
            "InstanceId", "LastReloadAmount", "_currentFireModeId", "InventoryPos", "ExaminedItem", "LockCounter",
            "Max", "MaxDurability", "MinDurabilityAfterRepair", "ExtendedHeight", "MaxUsageValue", "UsageCost",
            "ExpireDate", "IsFrozen", "LastFreezeTickTime"
        };

        /// <summary>Mean nothing for items that can't be used, such as materials.</summary>
        private static readonly HashSet<string> UsesLeft = new HashSet<string> { "CurrentUsageValue", "CurrentMaxUsageValue" };

        private const string ModifiedMark = "_custom"; // see BasePickupItem.IsModifiedItem

        private static DateTime Now { get { return UI.Resolve<SpaceTime>().Time; } }

        public static StackInfo Describe(BasePickupItem item, uint key)
        {
            var info = new StackInfo { Key = key, Id = item.Id, Count = Math.Max(1, (int)item.StackCount) };
            var wear = item.Comp<BreakableItemComponent>();
            if (wear != null)
            {
                info.Parts |= StackInfo.Part.Wear;
                info.Condition = Mathf.Clamp01(wear.CurrentPercent);
                info.Penalty = Mathf.Clamp01(wear.MaxPenaltyPercent);
            }
            var weapon = item.Comp<WeaponComponent>();
            if (weapon != null)
            {
                info.Parts |= StackInfo.Part.Weapon;
                info.Ammo = Math.Max(0, (int)weapon.CurrentAmmo);
                info.AmmoId = weapon.CurrentAmmoType == null ? "" : weapon.CurrentAmmoType.Id;
            }
            var uses = item.Comp<UsableItemComponent>();
            if (uses != null && item.IsUsable) // materials have uses too, but those mean nothing
            {
                info.Parts |= StackInfo.Part.Uses;
                info.UsesLeft = Math.Max(0, uses.CurrentUsageValue);
            }
            var expiry = item.Comp<ExpireComponent>();
            if (expiry != null && expiry.IsStarted)
            {
                // The two saves are on different dates, so send the time that's left. Time stops in the fridge.
                info.Parts |= StackInfo.Part.Expiry;
                DateTime from = expiry.IsFrozen ? expiry.LastFreezeTickTime : Now;
                info.HoursLeft = Mathf.Clamp((float)(expiry.ExpireDate - from).TotalHours, 0, 1000000);
            }
            var disk = item.Comp<DatadiskComponent>();
            if (disk != null)
            {
                info.Parts |= StackInfo.Part.Disk;
                info.UnlockId = disk.UnlockId ?? "";
            }
            var augmentation = item.Comp<AugmentationComponent>();
            if (augmentation != null)
            {
                info.Parts |= StackInfo.Part.Sockets;
                info.Sockets.AddRange(augmentation.RolledImplantSockets);
            }
            var launcher = item.Comp<LauncherComponent>();
            if (launcher != null)
            {
                info.Parts |= StackInfo.Part.Grenades;
                info.Grenades.AddRange(launcher.LoadedGrenadesIds);
            }
            return info;
        }

        /// <summary>Makes a new item, in no cargo yet. Null if our game doesn't have it, or it doesn't add up.</summary>
        public static BasePickupItem Build(StackInfo info, int count)
        {
            try
            {
                return TryBuild(info, count);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[QuasiTrade] Couldn't make " + info.Id + ": " + e);
                return null;
            }
        }

        private static BasePickupItem TryBuild(StackInfo info, int count)
        {
            if (info.Id.Contains(ModifiedMark)) return null; // means something else in every save
            var record = Data.Items.GetRecord(info.Id, true) as CompositeItemRecord;
            if (record == null || !(record.PrimaryRecord is ItemRecord) || ItemInteractionSystem.IsQuestItem(info.Id)) return null;
            BasePickupItem item = SingletonMonoBehaviour<ItemFactory>.Instance.CreateForInventory(info.Id);
            if (item == null || item.IsImplicit || count < 1 || count > info.Count) return null;
            if (count > 1 && item.Comp<StackableItemComponent>() == null) return null;
            item.StackCount = (short)count;

            var wear = item.Comp<BreakableItemComponent>();
            if (wear != null && info.Has(StackInfo.Part.Wear))
            {
                Set(wear, nameof(wear.MaxPenaltyPercent), info.Penalty);
                Set(wear, nameof(wear.CurrentPercent), info.Condition);
            }
            var weapon = item.Comp<WeaponComponent>();
            if (weapon != null && info.Has(StackInfo.Part.Weapon))
            {
                weapon.CurrentAmmo = (short)Math.Min(info.Ammo, weapon.MaxAmmo);
                AmmoRecord ammo = RecordOf<AmmoRecord>(info.AmmoId);
                if (ammo != null && weapon.RequireAmmo && ammo.AmmoType == weapon.RequiredAmmoType) weapon.CurrentAmmoType = ammo;
            }
            var uses = item.Comp<UsableItemComponent>();
            if (uses != null && item.IsUsable)
            {
                // The number is for the whole stack. A part of a stack is only offered if nothing in it was used.
                int most = count * uses.MaxUsageValue;
                uses.CurrentUsageValue = info.Has(StackInfo.Part.Uses) ? Math.Min(info.UsesLeft, most) : most;
                uses.SetCurrentMax();
            }
            var expiry = item.Comp<ExpireComponent>();
            if (expiry != null && expiry.IsStarted && info.Has(StackInfo.Part.Expiry))
            {
                // Never longer than a new one lasts.
                DateTime latest = expiry.ExpireDate, sent = Now.AddHours(info.HoursLeft);
                expiry.ExpireDate = sent < latest ? sent : latest;
            }
            var disk = item.Comp<DatadiskComponent>();
            if (disk != null)
            {
                DatadiskRecord diskRecord = item.Record<DatadiskRecord>();
                if (!info.Has(StackInfo.Part.Disk) || diskRecord == null || !diskRecord.UnlockIds.Contains(info.UnlockId)) return null;
                disk.SetUnlockId(info.UnlockId);
            }
            var augmentation = item.Comp<AugmentationComponent>();
            if (augmentation != null && info.Has(StackInfo.Part.Sockets))
            {
                foreach (KeyValuePair<string, int> socket in info.Sockets)
                {
                    if (!augmentation.RolledImplantSockets.ContainsKey(socket.Key)) return null;
                    WoundSlotRecord slot = Data.WoundSlots.GetRecord(socket.Key, true);
                    int most = Math.Max(slot.ImplantSocketsMax, slot.ImplantSocketsDefault);
                    augmentation.RolledImplantSockets[socket.Key] = Math.Min(socket.Value, most);
                }
            }
            var launcher = item.Comp<LauncherComponent>();
            if (launcher != null && weapon != null && info.Has(StackInfo.Part.Grenades))
            {
                if (info.Grenades.Count > weapon.MaxAmmo) return null;
                foreach (string id in info.Grenades)
                    if (RecordOf<GrenadeRecord>(id) == null) return null;
                launcher.LoadedGrenadesIds.Clear();
                launcher.LoadedGrenadesIds.AddRange(info.Grenades);
                weapon.CurrentAmmo = (short)info.Grenades.Count;
            }
            return item;
        }

        /// <summary>
        /// Why this item can't be traded, or null if it can. Makes a second one the way the other
        /// game will, and compares what the game would save, so nothing can get lost without anyone noticing.
        /// </summary>
        public static string WhyNot(BasePickupItem item, int count)
        {
            string name = Localization.Get("item." + item.Id + ".name");
            if (item.Locked) return "That item is locked.";
            if (item.IsModifiedItem) return "You changed " + name + " in a ship project, and another game can't copy that. So it can't be traded.";
            if (ItemInteractionSystem.IsQuestItem(item)) return "Quest items can't be traded.";
            var uses = item.Comp<UsableItemComponent>();
            if (count < item.StackCount && item.IsUsable && !uses.IsMax) return name + " is partly used, so only the whole stack can be traded.";
            try
            {
                BasePickupItem rebuilt = Build(Describe(item, 0), item.StackCount);
                if (rebuilt == null) return name + " can't be traded.";
                string before = Saved(item), after = Saved(rebuilt);
                if (before == after) return null;
                Debug.LogWarning("[QuasiTrade] Can't trade " + item.Id + " without losing something.\nHere: " + before + "\nThere: " + after);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[QuasiTrade] Can't trade " + item.Id + ": " + e);
            }
            return name + " has something special about it that can't be traded yet.";
        }

        private static string Saved(BasePickupItem item)
        {
            return Text(SaveToJSON.CreateNode(item), item.IsUsable);
        }

        /// <summary>The saved item without what may differ, and with its parts in a fixed order.</summary>
        private static string Text(JSONNode node, bool usable)
        {
            var parts = new List<string>();
            if (node.IsArray)
            {
                foreach (JSONNode child in node.AsArray.Children) parts.Add(Text(child, usable));
                parts.Sort(string.CompareOrdinal);
                return "[" + string.Join(",", parts) + "]";
            }
            if (!node.IsObject) return node.Value;
            foreach (KeyValuePair<string, JSONNode> entry in node.AsObject)
                if (!MayDiffer.Contains(entry.Key) && (usable || !UsesLeft.Contains(entry.Key)))
                    parts.Add(entry.Key + ":" + Text(entry.Value, usable));
            parts.Sort(string.CompareOrdinal);
            return "{" + string.Join(",", parts) + "}";
        }

        private static T RecordOf<T>(string id) where T : BasePickupItemRecord
        {
            var record = string.IsNullOrEmpty(id) ? null : Data.Items.GetRecord(id, true) as CompositeItemRecord;
            return record == null ? null : record.GetRecord<T>();
        }

        private static void Set(object owner, string property, object value)
        {
            PropertyInfo info = owner.GetType().GetProperty(property);
            if (info == null || !info.CanWrite) throw new MissingMemberException(owner.GetType().Name, property);
            info.SetValue(owner, value);
        }
    }
}
