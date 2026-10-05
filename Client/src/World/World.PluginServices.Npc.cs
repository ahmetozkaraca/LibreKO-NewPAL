using System;
using System.Collections.Generic;
using System.Linq;
using LibreKO.Domain;
using LibreKO.Plugins;

namespace LibreKO;

public partial class World
{
    private sealed class PluginNpcBridge : IGameNpc
    {
        private readonly World _w;
        public readonly PluginHooks Hooks;

        public PluginNpcBridge(World w)
        {
            _w = w;
            Hooks = new PluginHooks(w, GameFeed.Npc);
            Hooks.Visibility(w._npcPanel);
        }

        event Action? IGameNpc.Changed { add { } remove { } }
        event Action? IGameNpc.NotificationsChanged { add { } remove { } }

        public bool Open => _w._npcDialogShown;
        public string Title => _w._npcPanel.Title;
        public string Body => _w._npcBodyEmpty ? "" : _w._npcBody.Text;

        public IReadOnlyList<GameNpcOption> Options =>
            _w._npcMenu.Select((option, index) => new GameNpcOption(index, option.Label)).ToArray();

        public GameNpcQuest? Quest => _w._npcQuest is { } view ? QuestOf(view) : null;

        public IReadOnlyList<GameQuestNotification> Notifications
        {
            get
            {
                string self = Net.I.LastEnter.Name;
                return _w._questNotifications.Select(view => new GameQuestNotification(view.QuestId,
                    QuestMarkup.Plain(view.Title, self), QuestNotificationCaption(view), view.StateLabel,
                    QuestMarkup.Rich(view.Dialogue, self),
                    view.Topics.Select(topic => QuestMarkup.Plain(topic, self)).ToArray())).ToArray();
            }
        }

        public int NotificationIndex =>
            _w._questNotifications.Count == 0
                ? 0
                : Math.Clamp(_w._questNotificationIndex, 0, _w._questNotifications.Count - 1);

        private GameNpcQuest QuestOf(QuestView view)
        {
            var goals = new List<GameQuestGoal>();
            for (int i = 0; i < view.Objectives.Groups.Length; i++)
            {
                var goal = view.Objectives.Groups[i];
                goals.Add(new GameQuestGoal(QuestGoalName(goal), 0, null, view.Counts[i], goal.Count));
            }
            foreach (var transfer in view.Transfers.Where(t => t.Take))
                goals.Add(new GameQuestGoal(QuestTransferName(transfer), transfer.DisplayItemId,
                    ItemData.Icon(transfer.DisplayItemId), _w.QuestHeld(transfer), transfer.Count));
            return new GameNpcQuest(view.QuestId, view.Title, view.Dialogue.Length > 0 ? view.Dialogue : view.Journal,
                view.StateLabel, view.Objectives.AnyWillDo, goals,
                view.Transfers.Where(t => !t.Take).Select(Reward).ToArray(), view.Options.Select(Reward).ToArray(),
                view.CanAccept, view.CanClaim, QuestCanAbandon(view));
        }

        private static GameQuestReward Reward(QuestTransfer transfer) =>
            new(transfer.DisplayItemId, ItemData.Icon(transfer.DisplayItemId), QuestTransferName(transfer), transfer.Count);

        public void Select(int index)
        {
            if (!_w._npcDialogShown || index < 0 || index >= _w._npcMenu.Count) return;
            _w._npcMenu[index].Act();
        }

        public void AcceptQuest()
        {
            if (!_w._npcDialogShown || _w._npcQuest is not { CanAccept: true } view) return;
            _w.CloseNpcDialog();
            Net.I.SendQuestAccept(view.QuestId);
        }

        public void ClaimQuest(int rewardOption)
        {
            if (!_w._npcDialogShown || _w._npcQuest is not { CanClaim: true } view) return;
            bool choosing = view.Options.Length > 0;
            if (choosing && (rewardOption < 0 || rewardOption >= view.Options.Length)) return;
            _w._questRewardChoice = choosing ? rewardOption : GameNpcQuest.NoRewardOption;
            _w.CloseNpcDialog();
            Net.I.SendQuestComplete(view.QuestId, _w._questRewardChoice);
        }

        public void AbandonQuest()
        {
            if (!_w._npcDialogShown || _w._npcQuest is not { } view || !QuestCanAbandon(view)) return;
            _w.CloseNpcDialog();
            Net.I.SendQuestAbandon(view.QuestId);
        }

        public void Close() => _w.CloseNpcDialog();

        public bool TalkToNearest(string? nameFilter = null) =>
            !_w._selfDead && _w.TalkToNearestNpc(nameFilter?.Trim() ?? "");

        public void AnswerNotification(int questId, int choice)
        {
            var view = _w._questNotifications.Find(q => q.QuestId == questId);
            if (view == null || choice < 0 || choice >= view.Topics.Length) return;
            _w.AnswerQuestNotification(questId, choice);
        }

        public void StepNotification(int delta)
        {
            int step = GameRules.WrapStep(delta, _w._questNotifications.Count);
            if (step != 0) _w.StepQuestNotification(step);
        }

        public void DismissNotifications()
        {
            if (_w._questNotifications.Count > 0) _w.DismissQuestNotifications();
        }
    }
}
