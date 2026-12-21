using Moq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SCStreamDeck.ActionKeys.Settings;
using SCStreamDeck.Common;
using SCStreamDeck.Models;
using SCStreamDeck.Services.Keybinding;
using WindowsInput;
using WindowsInput.Native;

namespace Tests.Unit.Services.Keybinding;

public sealed class AxisControlTests
{
    [Theory]
    [InlineData("maxis_x", 2, 3, true, -6, 0)]
    [InlineData("maxis_y", -2, 2, false, 0, -4)]
    public void RotationMovesTheSelectedAxis(string axis, int ticks, int sensitivity, bool reverse, int x, int y)
    {
        Mock<IMouseSimulator> mouse = new();
        CreateOutput(mouse).Rotate(axis, ticks, sensitivity, reverse);
        mouse.Verify(m => m.MoveMouseBy(x, y), Times.Once);
        mouse.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("maxis_z", 2, 3, true, -1, 6)]
    [InlineData("mwheel", -2, 2, true, 1, 4)]
    [InlineData("mwheel", 1, 99, false, 1, 5)]
    [InlineData("mwheel", 1, 0, false, 1, 1)]
    [InlineData("mwheel_up", 2, 2, false, 1, 4)]
    [InlineData("mwheel_up", -2, 1, false, -1, 2)]
    [InlineData("mwheel_down", 2, 1, false, -1, 2)]
    [InlineData("mwheel_down", -2, 1, false, 1, 2)]
    [InlineData("mwheel_down", 1, 2, true, 1, 2)]
    public void RotationSendsIndividualWheelSteps(string axis, int ticks, int sensitivity, bool reverse, int direction, int count)
    {
        Mock<IMouseSimulator> mouse = new();
        CreateOutput(mouse).Rotate(axis, ticks, sensitivity, reverse);
        mouse.Verify(m => m.VerticalScroll(direction), Times.Exactly(count));
        mouse.VerifyNoOtherCalls();
    }

    [Fact]
    public void ExtremeTickValuesAreBounded()
    {
        Mock<IMouseSimulator> mouse = new();
        CreateOutput(mouse).Rotate("mwheel", int.MinValue, 5, true);
        mouse.Verify(m => m.VerticalScroll(1), Times.Exactly(500));
    }

    [Theory]
    [InlineData("js1_slider1")]
    [InlineData("xi_thumbly")]
    [InlineData("maxis_xy")]
    public void ControllerAndUnknownAxesAreNotExecutable(string binding) =>
        Assert.Null(AxisBinding.GetMouseOutput(binding));

    [Fact]
    public void SelectionMustStillBeAnActiveBinding()
    {
        KeybindingAction action = new() { ActionName = "move", MapName = "flight", MouseBinding = "mo1_maxis_x" };
        Assert.Equal("maxis_x", AxisBinding.ResolveOutput("v2|move|flight|mo1_maxis_x", action));
        Assert.Null(AxisBinding.ResolveOutput("v2|move|flight|maxis_y", action));
        Assert.Null(AxisBinding.ResolveOutput("v2|move|flight|js1_slider1", action));
        Assert.Null(AxisBinding.ResolveOutput("invalid", action));
    }

    [Fact]
    public void PickerIncludesAllGameAxisFunctionsAndCombinations()
    {
        KeybindingAction[] actions =
        [
            new()
            {
                ActionName = "move", MapName = "flight", UiLabel = "Move",
                MouseBinding = "maxis_x", DefaultAxisBindings = ["maxis_y"]
            },
            new()
            {
                ActionName = "look", MapName = "flight", UiLabel = "Look",
                MouseBinding = "lshift+maxis_x", JoystickBinding = "js1_slider1",
                GamepadBinding = "xi_thumbly", DefaultAxisBindings = ["lctrl+maxis_y"]
            },
            new() { ActionName = "other", MapName = "flight", UiLabel = "Other", MouseBinding = "maxis_x" },
            new() { ActionName = "unsupported", MapName = "flight", UiLabel = "Unsupported", MouseBinding = "mouse1+maxis_x" },
            new() { ActionName = "click", MapName = "flight", UiLabel = "Click", MouseBinding = "mouse1" }
        ];
        JArray groups = FunctionsPayloadBuilder.BuildAxisFunctionsPayload(actions, nint.Zero);
        Assert.Single(groups);
        JArray options = (JArray)groups[0]!["options"]!;
        Assert.Equal(6, options.Count);
        Assert.Equal("v2|look|flight|lshift+maxis_x", (string?)options[0]!["value"]);
        Assert.False((bool)options[0]!["disabled"]!);
        Assert.Equal("v2|look|flight|lctrl+maxis_y", (string?)options[1]!["value"]);
        Assert.True((bool)options[1]!["disabled"]!);
        Assert.Contains("Joystick", options[0]!["details"]!["devices"]!.ToString());
        Assert.Contains("Gamepad", options[0]!["details"]!["devices"]!.ToString());
        Assert.Contains(options, item => (string?)item["value"] == "v2|move|flight|maxis_x" && !(bool)item["disabled"]!);
        Assert.Contains(options, item => (string?)item["value"] == "v2|other|flight|maxis_x" && !(bool)item["disabled"]!);
        Assert.Contains(options, item => (string?)item["value"] == "v2|unsupported|flight|mouse1+maxis_x" && (bool)item["disabled"]!);
    }

    [Theory]
    [InlineData("lshift+maxis_x", "maxis_x", DirectInputKeyCode.DikLshift)]
    [InlineData("mo1_maxis_y+rctrl", "maxis_y", DirectInputKeyCode.DikRcontrol)]
    public void CombinedBindingResolvesOnlyWhileActive(string binding, string axis, DirectInputKeyCode key)
    {
        KeybindingAction action = new() { ActionName = "look", MapName = "flight", MouseBinding = binding };
        Assert.True(AxisBinding.TryResolve($"v2|look|flight|{binding}", action, out string output, out var keys));
        Assert.Equal(axis, output);
        Assert.Equal([key], keys);
        Assert.False(AxisBinding.TryResolve("v2|look|flight|lalt+maxis_x", action, out _, out _));
    }

    [Fact]
    public void PickerIncludesActiveWheelStepsAndKeyboardCombinations()
    {
        KeybindingAction[] actions =
        [
            new() { ActionName = "speed_up", MapName = "flight", UiLabel = "Speed up",
                KeyboardBinding = "lalt+mwheel_up", DefaultAxisBindings = ["lalt+mwheel_down"] },
            new() { ActionName = "zoom", MapName = "flight", UiLabel = "Zoom", MouseBinding = "mo1_mwheel_down" },
            new() { ActionName = "fire", MapName = "flight", UiLabel = "Fire", MouseBinding = "mouse1" }
        ];
        JArray options = (JArray)FunctionsPayloadBuilder.BuildAxisFunctionsPayload(actions, nint.Zero)[0]!["options"]!;
        Assert.Equal(3, options.Count);
        Assert.Contains(options, item => (string?)item["value"] == "v2|speed_up|flight|lalt+mwheel_up" && !(bool)item["disabled"]!);
        Assert.Contains(options, item => (string?)item["value"] == "v2|speed_up|flight|lalt+mwheel_down" && (bool)item["disabled"]!);
        Assert.Contains(options, item => (string?)item["value"] == "v2|zoom|flight|mo1_mwheel_down" && !(bool)item["disabled"]!);
        Assert.True(AxisBinding.TryResolve("v2|speed_up|flight|lalt+mwheel_up", actions[0], out string output, out var keys));
        Assert.Equal("mwheel_up", output);
        Assert.Equal([DirectInputKeyCode.DikLalt], keys);
        Assert.False(AxisBinding.TryResolve("v2|speed_up|flight|lalt+mwheel_down", actions[0], out _, out _));
    }

    [Fact]
    public void WheelCombinationHoldsKeysUntilAllStepsAreSent()
    {
        Mock<IKeyboardSimulator> keyboard = new(MockBehavior.Strict);
        Mock<IMouseSimulator> mouse = new(MockBehavior.Strict);
        MockSequence sequence = new();
        keyboard.InSequence(sequence).Setup(k => k.KeyDown(DirectInputKeyCode.DikLalt)).Returns(keyboard.Object);
        mouse.InSequence(sequence).Setup(m => m.VerticalScroll(-1)).Returns(mouse.Object);
        mouse.InSequence(sequence).Setup(m => m.VerticalScroll(-1)).Returns(mouse.Object);
        keyboard.InSequence(sequence).Setup(k => k.KeyUp(DirectInputKeyCode.DikLalt)).Returns(keyboard.Object);
        Mock<IInputSimulator> input = new();
        input.SetupGet(i => i.Mouse).Returns(mouse.Object);
        input.SetupGet(i => i.Keyboard).Returns(keyboard.Object);
        new AxisOutputService(input.Object).Rotate("mwheel_up", [DirectInputKeyCode.DikLalt], -1, 2, false);
        keyboard.Verify(k => k.KeyDown(DirectInputKeyCode.DikLalt), Times.Once);
        mouse.Verify(m => m.VerticalScroll(-1), Times.Exactly(2));
        keyboard.Verify(k => k.KeyUp(DirectInputKeyCode.DikLalt), Times.Once);
    }

    [Fact]
    public void WheelDefaultsAreCapturedDuringExtraction()
    {
        const string xml = """
            <root><actionmap name="flight" UILabel="Flight" UICategory="Flight">
              <action name="speed" UILabel="Speed" keyboard="lalt+mwheel_up" />
            </actionmap></root>
            """;
        List<KeybindingActionData> actions = new KeybindingXmlParserService().ParseXmlToActions(xml);
        Assert.Equal(["lalt+mwheel_up"], Assert.IsType<string[]>(actions[0].DefaultAxisBindings));
    }

    [Theory]
    [InlineData("lshift+maxis_x+maxis_y")]
    [InlineData("unknown+maxis_x")]
    [InlineData("lshift++maxis_x")]
    [InlineData("mouse1+maxis_x")]
    [InlineData("mwheel_up+mwheel_down")]
    [InlineData("mouse1+mwheel_up")]
    [InlineData("unknown+mwheel_down")]
    public void UnsupportedCombinationsAreRejected(string binding) =>
        Assert.False(AxisBinding.TryParse(binding, out _, out _));

    [Fact]
    public void RotationHoldsCombinationKeysOnlyDuringMouseMovement()
    {
        Mock<IKeyboardSimulator> keyboard = new(MockBehavior.Strict);
        Mock<IMouseSimulator> mouse = new(MockBehavior.Strict);
        MockSequence sequence = new();
        keyboard.InSequence(sequence).Setup(k => k.KeyDown(DirectInputKeyCode.DikLshift)).Returns(keyboard.Object);
        keyboard.InSequence(sequence).Setup(k => k.KeyDown(DirectInputKeyCode.DikA)).Returns(keyboard.Object);
        mouse.InSequence(sequence).Setup(m => m.MoveMouseBy(2, 0)).Returns(mouse.Object);
        keyboard.InSequence(sequence).Setup(k => k.KeyUp(DirectInputKeyCode.DikA)).Returns(keyboard.Object);
        keyboard.InSequence(sequence).Setup(k => k.KeyUp(DirectInputKeyCode.DikLshift)).Returns(keyboard.Object);
        Mock<IInputSimulator> input = new();
        input.SetupGet(i => i.Mouse).Returns(mouse.Object);
        input.SetupGet(i => i.Keyboard).Returns(keyboard.Object);
        new AxisOutputService(input.Object).Rotate("maxis_x", [DirectInputKeyCode.DikLshift, DirectInputKeyCode.DikA], 2, 1, false);
        keyboard.Verify(k => k.KeyDown(DirectInputKeyCode.DikLshift), Times.Once);
        keyboard.Verify(k => k.KeyDown(DirectInputKeyCode.DikA), Times.Once);
        mouse.Verify(m => m.MoveMouseBy(2, 0), Times.Once);
        keyboard.Verify(k => k.KeyUp(DirectInputKeyCode.DikA), Times.Once);
        keyboard.Verify(k => k.KeyUp(DirectInputKeyCode.DikLshift), Times.Once);
    }

    [Fact]
    public void RotationReleasesKeysWhenMouseOutputFails()
    {
        Mock<IKeyboardSimulator> keyboard = new();
        Mock<IMouseSimulator> mouse = new();
        mouse.Setup(m => m.MoveMouseBy(It.IsAny<int>(), It.IsAny<int>())).Throws<InvalidOperationException>();
        Mock<IInputSimulator> input = new();
        input.SetupGet(i => i.Mouse).Returns(mouse.Object);
        input.SetupGet(i => i.Keyboard).Returns(keyboard.Object);
        Assert.Throws<InvalidOperationException>(() =>
            new AxisOutputService(input.Object).Rotate("maxis_x", [DirectInputKeyCode.DikLshift], 1, 1, false));
        keyboard.Verify(k => k.KeyUp(DirectInputKeyCode.DikLshift), Times.Once);
    }

    [Fact]
    public void SettingsDefaultToExistingModeAndRetainBothAssignments()
    {
        DialSettings settings = JObject.Parse("""
            {"rotateLeftFunction":"left","pressFunction":"push","axisFunction":"v2|move|flight|maxis_x"}
            """).ToObject<DialSettings>()!;
        Assert.False(settings.AxisMode);
        Assert.Equal(1, settings.AxisSensitivity);
        settings.AxisMode = true;
        JObject saved = JObject.FromObject(settings);
        Assert.Equal("left", (string?)saved["rotateLeftFunction"]);
        Assert.Equal("push", (string?)saved["pressFunction"]);
        Assert.Equal("v2|move|flight|maxis_x", (string?)saved["axisFunction"]);
    }

    [Fact]
    public async Task ExtractedDefaultAxisSurvivesOverrideAndReloadAsDisabled()
    {
        const string xml = """
            <root><actionmap name="flight" UILabel="Flight" UICategory="Flight">
              <action name="move" UILabel="Move" mouse="lshift+maxis_x" />
            </actionmap></root>
            """;
        List<KeybindingActionData> actions = new KeybindingXmlParserService().ParseXmlToActions(xml);
        Assert.Equal(["lshift+maxis_x"], Assert.IsType<string[]>(actions[0].DefaultAxisBindings));
        UserOverrides overrides = new(
            new Dictionary<string, string?>(),
            new Dictionary<string, string?> { ["move"] = "lctrl+maxis_y" },
            new Dictionary<string, string?>(), new Dictionary<string, string?>(),
            new Dictionary<string, IReadOnlyDictionary<string, string?>>(),
            new Dictionary<string, IReadOnlyDictionary<string, string?>>(),
            new Dictionary<string, IReadOnlyDictionary<string, string?>>(),
            new Dictionary<string, IReadOnlyDictionary<string, string?>>());
        UserOverrideParser.ApplyOverrides(actions, overrides);
        KeybindingDataFile data = new()
        {
            Metadata = new KeybindingMetadata { Language = "EN", DataP4KPath = @"C:\Data.p4k" },
            Actions = actions
        };
        string file = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(file, JsonConvert.SerializeObject(data));
            KeybindingLoaderService loader = new(new SystemFileSystem());
            Assert.True(await loader.LoadKeybindingsAsync(file));
            Assert.True(loader.TryGetAction("v2|move|flight", out KeybindingAction? action));
            Assert.NotNull(action);
            Assert.Equal("maxis_y", AxisBinding.ResolveOutput("v2|move|flight|lctrl+maxis_y", action));
            Assert.Null(AxisBinding.ResolveOutput("v2|move|flight|lshift+maxis_x", action));
            JArray options = (JArray)FunctionsPayloadBuilder.BuildAxisFunctionsPayload(loader.GetAllActions(), nint.Zero)[0]!["options"]!;
            Assert.Contains(options, item => (string?)item["value"] == "v2|move|flight|lshift+maxis_x" && (bool)item["disabled"]!);
            Assert.Contains(options, item => (string?)item["value"] == "v2|move|flight|lctrl+maxis_y" && !(bool)item["disabled"]!);
        }
        finally
        {
            File.Delete(file);
        }
    }

    private static AxisOutputService CreateOutput(Mock<IMouseSimulator> mouse)
    {
        Mock<IInputSimulator> input = new();
        input.SetupGet(i => i.Mouse).Returns(mouse.Object);
        return new AxisOutputService(input.Object);
    }
}
