using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Utility;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace GatherBuddy.Automation;

public abstract unsafe class AddonMasterBase<T> where T : unmanaged
{
    protected AddonMasterBase(nint addon)
    {
        Addon = (T*)addon;
    }

    protected AddonMasterBase(void* addon)
    {
        Addon = (T*)addon;
    }

    public T* Addon { get; }
    public AtkUnitBase* Base => (AtkUnitBase*)Addon;

    protected bool ClickButtonIfEnabled(AtkComponentButton* button)
    {
        if (button == null)
        {
            return false;
        }

        if (button->IsEnabled && button->AtkComponentBase.OwnerNode->AtkResNode.IsVisible())
        {
            var btnRes = button->AtkComponentBase.OwnerNode->AtkResNode;
            var evt = (AtkEvent*)btnRes.AtkEventManager.Event;
            Base->ReceiveEvent(evt->State.EventType, (int)evt->Param, btnRes.AtkEventManager.Event);
            return true;
        }
        return false;
    }

    protected AtkEvent CreateAtkEvent(byte flags = 0)
    {
        var evt = new AtkEvent
        {
            Listener = (AtkEventListener*)Base,
            Target = &AtkStage.Instance()->AtkEventTarget,
            Param = 0,
            NextEvent = null
        };
        return evt;
    }
}

public static unsafe class AddonMaster
{
    public class SelectYesno : AddonMasterBase<AddonSelectYesno>
    {
        public SelectYesno(nint addon) : base(addon) { }
        public SelectYesno(void* addon) : base(addon) { }

        public string TextLegacy
        {
            get
            {
                return Addon->PromptText != null ? NormalizePromptText(Addon->PromptText->NodeText.AsDalamudSeString().TextValue) : string.Empty;
            }
        }

        public static string NormalizePromptText(string text)
            => System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ").Trim();

        public void Yes()
        {
            if (Addon->YesButton != null && Addon->YesButton->IsEnabled)
            {
                Callback.Fire(Base, true, 0);
            }
        }

        public bool CheckConfirmBox()
        {
            var checkbox = Addon->ConfirmCheckBox;
            if (checkbox == null || !checkbox->IsEnabled || checkbox->IsChecked)
            {
                return false;
            }

            var checkboxNode = checkbox->OwnerNode;
            if (checkboxNode == null || !checkboxNode->AtkResNode.IsVisible()
             || (checkbox->AtkResNode != null && !checkbox->AtkResNode->IsVisible()))
            {
                return false;
            }

            var eventPointer = checkboxNode->AtkResNode.AtkEventManager.Event;
            if (eventPointer == null)
            {
                return false;
            }

            var atkEvent = eventPointer;
            for (var current = eventPointer; current != null; current = current->NextEvent)
            {
                if (current->State.EventType == AtkEventType.ButtonClick)
                {
                    atkEvent = current;
                    break;
                }
            }

            checkbox->SetChecked(true);
            var data = stackalloc AtkEventData[1];
            data[0] = default;
            Base->ReceiveEvent(atkEvent->State.EventType, (int)atkEvent->Param, atkEvent, data);
            return true;
        }

        public void No() => ClickButtonIfEnabled(Addon->NoButton);
    }

    public class SelectString : AddonMasterBase<AddonSelectString>
    {
        public SelectString(nint addon) : base(addon) { }
        public SelectString(void* addon) : base(addon) { }

        public int EntryCount => Addon->PopupMenu.PopupMenu.EntryCount;

        public Entry[] Entries
        {
            get
            {
                var ret = new Entry[EntryCount];
                for (var i = 0; i < ret.Length; i++)
                {
                    ret[i] = new Entry(this, i);
                }
                return ret;
            }
        }

        public readonly struct Entry(AddonMaster.SelectString parent, int index)
        {
            private readonly SelectString _parent = parent;
            public int Index { get; init; } = index;

            public void Select()
            {
                Callback.Fire(_parent.Base, true, Index);
            }
        }
    }

    public class Talk : AddonMasterBase<AddonTalk>
    {
        public Talk(nint addon) : base(addon) { }
        public Talk(void* addon) : base(addon) { }

        public void Click()
        {
            var evt = stackalloc AtkEvent[1]
            {
                CreateAtkEvent(132),
            };
            var data = stackalloc AtkEventData[1];
            for (var i = 0; i < sizeof(AtkEventData); i++)
            {
                ((byte*)data)[i] = 0;
            }
            Base->ReceiveEvent(AtkEventType.MouseDown, 0, evt, data);
            Base->ReceiveEvent(AtkEventType.MouseClick, 0, evt, data);
            Base->ReceiveEvent(AtkEventType.MouseUp, 0, evt, data);
        }
    }

    public class Repair : AddonMasterBase<AddonRepair>
    {
        public Repair(nint addon) : base(addon) { }
        public Repair(void* addon) : base(addon) { }

        public void RepairAll()
        {
            var btn = Addon->RepairAllButton;
            GatherBuddy.Log.Debug($"[Repair] RepairAllButton: null={btn == null}, enabled={btn != null && btn->IsEnabled}, visible={btn != null && btn->AtkComponentBase.OwnerNode->AtkResNode.IsVisible()}");
            if (ClickButtonIfEnabled(btn))
            {
                Callback.Fire(Base, true, 0);
                GatherBuddy.Log.Debug("[Repair] Fired callback(0) on Repair addon");
            }
        }
    }

    public class ContentsFinderConfirm : AddonMasterBase<AddonContentsFinderConfirm>
    {
        public ContentsFinderConfirm(nint addon) : base(addon) { }
        public ContentsFinderConfirm(void* addon) : base(addon) { }

        public void Commence()
        {
            if (Addon->CommenceButton != null && Addon->CommenceButton->IsEnabled && Addon->CommenceButton->AtkComponentBase.OwnerNode->AtkResNode.IsVisible())
            {
                Callback.Fire(Base, true, 8);
            }
        }

        public void Withdraw() => ClickButtonIfEnabled(Addon->WithdrawButton);
        public void Wait() => ClickButtonIfEnabled(Addon->WaitButton);
    }

    public class PurifyResult : AddonMasterBase<AtkUnitBase>
    {
        public PurifyResult(nint addon) : base(addon) { }
        public PurifyResult(void* addon) : base(addon) { }

        public SeString BannerSeString => Base->GetTextNodeById(2)->NodeText.AsDalamudSeString();
        public string BannerText => BannerSeString.ToString();
        public AtkComponentButton* AutomaticButton => Addon->GetComponentButtonById(19);
        public AtkComponentButton* CloseButton => Addon->GetComponentButtonById(20);

        public void Automatic() => ClickButtonIfEnabled(AutomaticButton);
        public void Close() => ClickButtonIfEnabled(CloseButton);
    }

    public class MaterializeDialog : AddonMasterBase<AtkUnitBase>
    {
        public MaterializeDialog(nint addon) : base(addon) { }
        public MaterializeDialog(void* addon) : base(addon) { }
        public MaterializeDialog(AtkUnitBase* addon) : base((nint)addon) { }

        public void Materialize()
        {
            if (Base != null && Base->IsReady)
            {
                Callback.Fire(Base, true, 0);
            }
        }
    }
}
