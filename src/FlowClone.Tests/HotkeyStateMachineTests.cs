using System.Windows.Input;
using FlowClone.Hotkeys;

namespace FlowClone.Tests;

public class HotkeyStateMachineTests
{
    private static HotkeyStateMachine CreateBare(out List<DictationTrigger> triggers)
    {
        var machine = new HotkeyStateMachine { Hotkey = new HotkeyDefinition(Key.RightAlt) };
        var captured = new List<DictationTrigger>();
        machine.Triggered += captured.Add;
        triggers = captured;
        return machine;
    }

    [Fact]
    public void HoldToTalk_StartsOnDown_StopsOnRelease()
    {
        var machine = CreateBare(out var triggers);

        var suppressDown = machine.OnKeyDown(Key.RightAlt, isRepeat: false, isInjected: false, nowMs: 0);
        var suppressUp = machine.OnKeyUp(Key.RightAlt, isInjected: false, nowMs: 1800);

        Assert.True(suppressDown);
        Assert.True(suppressUp);
        Assert.Equal([DictationTrigger.Start, DictationTrigger.Stop], triggers);
        Assert.False(machine.IsRecording);
    }

    [Fact]
    public void BareHotkey_NoModifierReportedDownAfterKeyUp()
    {
        var machine = CreateBare(out _);

        machine.OnKeyDown(Key.RightAlt, false, false, 0);
        Assert.True(machine.IsAnyModifierDown);

        machine.OnKeyUp(Key.RightAlt, false, 1800);

        Assert.False(machine.IsAnyModifierDown);
    }

    [Fact]
    public void ChordModifiers_RemainReportedUntilReleased()
    {
        var machine = new HotkeyStateMachine
        {
            Hotkey = new HotkeyDefinition(Key.Space, HotkeyModifiers.Control | HotkeyModifiers.Shift),
        };

        machine.OnKeyDown(Key.LeftCtrl, false, false, 0);
        machine.OnKeyDown(Key.LeftShift, false, false, 10);
        machine.OnKeyDown(Key.Space, false, false, 20);
        machine.OnKeyUp(Key.Space, false, 1000);

        Assert.True(machine.IsAnyModifierDown);

        machine.OnKeyUp(Key.LeftCtrl, false, 1010);
        Assert.True(machine.IsAnyModifierDown);

        machine.OnKeyUp(Key.LeftShift, false, 1020);
        Assert.False(machine.IsAnyModifierDown);
    }

    [Fact]
    public void TapBelowThreshold_IsDiscarded()
    {
        var machine = CreateBare(out var triggers);

        machine.OnKeyDown(Key.RightAlt, false, false, 0);
        machine.OnKeyUp(Key.RightAlt, false, 120);

        Assert.Equal([DictationTrigger.Start, DictationTrigger.Cancel], triggers);
    }

    [Fact]
    public void AutoRepeat_DoesNotStartAgain()
    {
        var machine = CreateBare(out var triggers);

        machine.OnKeyDown(Key.RightAlt, false, false, 0);
        machine.OnKeyDown(Key.RightAlt, isRepeat: true, isInjected: false, nowMs: 0);
        machine.OnKeyDown(Key.RightAlt, isRepeat: true, isInjected: false, nowMs: 0);
        machine.OnKeyUp(Key.RightAlt, false, 900);

        Assert.Equal([DictationTrigger.Start, DictationTrigger.Stop], triggers);
    }

    [Fact]
    public void ToggleMode_AlternatesOnPresses()
    {
        var machine = CreateBare(out var triggers);
        machine.ToggleMode = true;

        machine.OnKeyDown(Key.RightAlt, false, false, 0);
        machine.OnKeyUp(Key.RightAlt, false, 80);
        machine.OnKeyDown(Key.RightAlt, false, false, 1000);
        machine.OnKeyUp(Key.RightAlt, false, 1080);

        Assert.Equal([DictationTrigger.Start, DictationTrigger.Stop], triggers);
    }

    [Fact]
    public void OtherKeyWhileHeld_CancelsTheGesture()
    {
        var machine = CreateBare(out var triggers);

        machine.OnKeyDown(Key.RightAlt, false, false, 0);
        machine.OnKeyDown(Key.A, false, false, 60);
        machine.OnKeyUp(Key.A, false, 70);
        machine.OnKeyUp(Key.RightAlt, false, 500);

        Assert.Equal([DictationTrigger.Start, DictationTrigger.Cancel], triggers);
        Assert.DoesNotContain(DictationTrigger.Stop, triggers);
    }

    [Fact]
    public void BareModifier_WithSyntheticAltGrCtrl_StillStarts()
    {
        var machine = CreateBare(out var triggers);

        // Windows sends LeftCtrl down immediately before a Right Alt (AltGr) down.
        machine.OnKeyDown(Key.LeftCtrl, false, false, 0);
        machine.OnKeyDown(Key.RightAlt, false, false, 2);
        machine.OnKeyUp(Key.LeftCtrl, false, 900);
        machine.OnKeyUp(Key.RightAlt, false, 920);

        Assert.Equal([DictationTrigger.Start, DictationTrigger.Stop], triggers);
    }

    [Fact]
    public void BareModifierPressedWhileTyping_DoesNotStart()
    {
        var machine = CreateBare(out var triggers);

        machine.OnKeyDown(Key.A, false, false, 0);
        var suppress = machine.OnKeyDown(Key.RightAlt, false, false, 10);
        machine.OnKeyUp(Key.RightAlt, false, 40);

        Assert.False(suppress);
        Assert.Empty(triggers);
    }

    [Fact]
    public void Chord_RequiresExactModifiers()
    {
        var machine = new HotkeyStateMachine
        {
            Hotkey = new HotkeyDefinition(Key.Space, HotkeyModifiers.Control | HotkeyModifiers.Shift),
        };
        var triggers = new List<DictationTrigger>();
        machine.Triggered += triggers.Add;

        machine.OnKeyDown(Key.LeftCtrl, false, false, 0);
        machine.OnKeyDown(Key.Space, false, false, 20);
        Assert.Empty(triggers);

        machine.OnKeyUp(Key.Space, false, 30);
        machine.OnKeyDown(Key.LeftShift, false, false, 40);
        machine.OnKeyDown(Key.Space, false, false, 60);
        machine.OnKeyUp(Key.Space, false, 900);

        Assert.Equal([DictationTrigger.Start, DictationTrigger.Stop], triggers);
    }

    [Fact]
    public void ExtraModifier_PreventsChordMatch()
    {
        var machine = new HotkeyStateMachine
        {
            Hotkey = new HotkeyDefinition(Key.Space, HotkeyModifiers.Control),
        };
        var triggers = new List<DictationTrigger>();
        machine.Triggered += triggers.Add;

        machine.OnKeyDown(Key.LeftCtrl, false, false, 0);
        machine.OnKeyDown(Key.LeftAlt, false, false, 5);
        machine.OnKeyDown(Key.Space, false, false, 10);

        Assert.Empty(triggers);
    }

    [Fact]
    public void InjectedKeys_AreIgnored()
    {
        var machine = CreateBare(out var triggers);

        Assert.False(machine.OnKeyDown(Key.RightAlt, false, isInjected: true, nowMs: 0));
        Assert.False(machine.OnKeyUp(Key.RightAlt, isInjected: true, nowMs: 100));
        Assert.Empty(triggers);
    }

    [Fact]
    public void StuckKeyUp_WithoutDown_IsIgnored()
    {
        var machine = CreateBare(out var triggers);

        Assert.False(machine.OnKeyUp(Key.RightAlt, false, 100));
        Assert.Empty(triggers);
    }

    [Fact]
    public void Escape_CancelsRecording()
    {
        var machine = CreateBare(out var triggers);

        machine.OnKeyDown(Key.RightAlt, false, false, 0);
        machine.OnKeyDown(Key.Escape, false, false, 500);
        machine.OnKeyDown(Key.Escape, true, false, 520);
        machine.OnKeyUp(Key.Escape, false, 530);
        machine.OnKeyUp(Key.RightAlt, false, 900);

        Assert.Equal([DictationTrigger.Start, DictationTrigger.Cancel], triggers);
    }

    [Fact]
    public void Shutdown_CancelsActiveRecording()
    {
        var machine = CreateBare(out var triggers);
        machine.OnKeyDown(Key.RightAlt, false, false, 0);

        machine.Shutdown();
        machine.OnKeyUp(Key.RightAlt, false, 1000);

        Assert.Equal([DictationTrigger.Start, DictationTrigger.Cancel], triggers);
        Assert.False(machine.IsRecording);
    }

    [Fact]
    public void ChangingHotkey_ResetsState()
    {
        var machine = CreateBare(out var triggers);
        machine.OnKeyDown(Key.RightAlt, false, false, 0);

        machine.Hotkey = HotkeyDefinition.Parse(new FlowClone.Settings.HotkeySettings
        {
            Key = "Space",
            Modifiers = "Control + Shift",
        });

        Assert.Equal([DictationTrigger.Start, DictationTrigger.Cancel], triggers);
        Assert.False(machine.IsRecording);
    }

    [Fact]
    public void AutoRepeat_WhileHoldingHotkey_IsSuppressed()
    {
        var machine = CreateBare(out _);
        machine.OnKeyDown(Key.RightAlt, false, false, 0);

        Assert.True(machine.OnKeyDown(Key.RightAlt, isRepeat: true, isInjected: false, nowMs: 0));
        Assert.True(machine.OnKeyDown(Key.RightAlt, isRepeat: false, isInjected: false, nowMs: 0));
    }

    [Fact]
    public void ChordRepeat_WhileHeld_IsSuppressed()
    {
        var machine = new HotkeyStateMachine
        {
            Hotkey = new HotkeyDefinition(Key.Space, HotkeyModifiers.Control | HotkeyModifiers.Shift),
        };
        machine.OnKeyDown(Key.LeftCtrl, false, false, 0);
        machine.OnKeyDown(Key.LeftShift, false, false, 1);
        machine.OnKeyDown(Key.Space, false, false, 2);

        Assert.True(machine.OnKeyDown(Key.Space, isRepeat: true, isInjected: false, nowMs: 50));
    }

    [Fact]
    public void RejectRecording_InToggleMode_AllowsNextPressToStartAgain()
    {
        var machine = CreateBare(out var triggers);
        machine.ToggleMode = true;

        machine.OnKeyDown(Key.RightAlt, false, false, 0);
        machine.OnKeyUp(Key.RightAlt, false, 100);
        machine.RejectRecording();
        machine.OnKeyDown(Key.RightAlt, false, false, 500);
        machine.OnKeyUp(Key.RightAlt, false, 600);

        Assert.Equal([DictationTrigger.Start, DictationTrigger.Start], triggers);
        Assert.True(machine.IsRecording);
    }

    [Fact]
    public void PruneKeys_DoesNotCancelActiveRecording_WhenHotkeyStateLooksUp()
    {
        var machine = CreateBare(out var triggers);
        machine.OnKeyDown(Key.RightAlt, false, false, 0);

        // Suppressed key events are invisible to GetAsyncKeyState; this must not cancel.
        machine.PruneKeys(_ => false, Key.RightAlt);

        Assert.True(machine.IsRecording);
        Assert.Single(triggers);
    }

    [Fact]
    public void RecoverStaleGesture_ClearsMissedKeyUp_OnlyWhenIdle()
    {
        var machine = CreateBare(out var triggers);
        machine.OnKeyDown(Key.RightAlt, false, false, 0);

        Assert.False(machine.RecoverStaleGesture(nowMs: 1000, idleMilliseconds: 2000));
        Assert.True(machine.IsRecording);

        machine.OnKeyUp(Key.RightAlt, false, 100);
        Assert.False(machine.RecoverStaleGesture(nowMs: 5000, idleMilliseconds: 2000));
        Assert.Equal([DictationTrigger.Start, DictationTrigger.Cancel], triggers);
    }

    [Fact]
    public void RecoverStaleGesture_ClearsStuckGestureAfterCancel()
    {
        var machine = CreateBare(out var triggers);
        machine.OnKeyDown(Key.RightAlt, false, false, 0);
        machine.OnKeyDown(Key.Escape, false, false, 500);
        machine.OnKeyUp(Key.Escape, false, 510);

        // Key-up for RightAlt was lost; recording is already cancelled.
        Assert.True(machine.RecoverStaleGesture(nowMs: 3000, idleMilliseconds: 2000));
        Assert.Equal([DictationTrigger.Start, DictationTrigger.Cancel], triggers);
    }

    [Fact]
    public void PruneKeys_LeavesHeldKeysAlone()
    {
        var machine = CreateBare(out var triggers);
        machine.OnKeyDown(Key.RightAlt, false, false, 0);

        machine.PruneKeys(_ => true, Key.RightAlt);

        Assert.True(machine.IsRecording);
        Assert.Single(triggers);
    }

    [Fact]
    public void BareModifier_KeyUpSuppressed_EvenAfterCancel()
    {
        var machine = CreateBare(out _);

        machine.OnKeyDown(Key.RightAlt, false, false, 0);
        machine.OnKeyDown(Key.B, false, false, 50);
        machine.OnKeyUp(Key.B, false, 60);

        Assert.True(machine.OnKeyUp(Key.RightAlt, false, 200));
    }
}
