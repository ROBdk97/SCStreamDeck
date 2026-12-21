using FluentAssertions;
using Newtonsoft.Json.Linq;
using SCStreamDeck.ActionKeys;
using SCStreamDeck.ActionKeys.Settings;
using SCStreamDeck.Models;
using SCStreamDeck.Services.Telemetry;

namespace Tests.Unit.ActionKeys;

public sealed class AdaptiveDialTests
{
    [Theory]
    [InlineData(true, true, "adaptiveDial.telemetry.json", false)]
    [InlineData(false, true, "adaptiveDial.caption.json", true)]
    [InlineData(false, false, "adaptiveDial.json", true)]
    public void TelemetryCaptionUsesAReadableLayoutWithoutTheIcon(bool telemetry, bool text, string name, bool hasIcon)
    {
        string layout = SCDialActionBase.ResolveCaptionLayout(telemetry, text);
        Path.GetFileName(layout).Should().Be(name);
        JObject asset = JObject.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, layout)));
        var items = (JArray)asset["items"]!;
        items.Any(item => (string?)item["key"] == "icon").Should().Be(hasIcon);
        if (telemetry)
        {
            JToken caption = items.Single(item => (string?)item["key"] == "caption");
            caption["rect"]![3]!.Value<int>().Should().BeGreaterThan(20);
        }
    }

    [Theory]
    [InlineData(true, 1, true, false)]
    [InlineData(true, 2, false, true)]
    [InlineData(false, 1, true, true)]
    [InlineData(true, 0, false, false)]
    public void RotationWhilePressedKeepsTheCapturedMode(bool pressed, int activeMode, bool configuredMode, bool expected) =>
        AdaptiveDial.UseTelemetryForRotation(pressed, activeMode, configuredMode).Should().Be(expected);

    [Theory]
    [InlineData(0, "left")]
    [InlineData(66, "left")]
    [InlineData(67, "middle")]
    [InlineData(132, "middle")]
    [InlineData(133, "right")]
    [InlineData(199, "right")]
    [InlineData(-1, null)]
    [InlineData(200, null)]
    public void TouchZonesSelectIndependentFunctions(int x, string? expected)
    {
        DialSettings settings = new()
        {
            TouchFunctionsEnabled = true,
            PressFunction = "push",
            TouchLeftFunction = "left",
            TouchMiddleFunction = "middle",
            TouchRightFunction = "right"
        };
        AdaptiveDial.ResolveTouchFunction(settings, [x, 50]).Should().Be(expected);
        AdaptiveDial.ResolveTouchFunction(settings, [x, -1]).Should().BeNull();
    }

    [Fact]
    public void TouchZonesAreOptInAndInvalidCoordinatesDoNotTriggerBindings()
    {
        DialSettings settings = new() { PressFunction = "push", TouchLeftFunction = "left" };
        AdaptiveDial.ResolveTouchFunction(settings, null).Should().Be("push");
        settings.TouchFunctionsEnabled = true;
        AdaptiveDial.ResolveTouchFunction(settings, null).Should().BeNull();
        AdaptiveDial.ResolveTouchFunction(settings, [0]).Should().BeNull();
        AdaptiveDial.ResolveTouchFunction(settings, [0, 100]).Should().BeNull();
        AdaptiveDial.ResolveTouchFunction(settings, [150, 50]).Should().BeNull();
    }

    [Fact]
    public void UnconfiguredTouchZoneRemainsInactiveInAxisMode()
    {
        DialSettings settings = new()
        {
            TouchFunctionsEnabled = true,
            AxisMode = true,
            RotateLeftFunction = "rotate-left",
            RotateRightFunction = "rotate-right",
            PressFunction = "push",
            TouchLeftFunction = "left",
            TouchMiddleFunction = " ",
            TouchRightFunction = null
        };

        AdaptiveDial.ResolveTouchFunction(settings, [20, 50]).Should().Be("left");
        AdaptiveDial.ResolveTouchFunction(settings, [100, 50]).Should().BeNull();
        AdaptiveDial.ResolveTouchFunction(settings, [170, 50]).Should().BeNull();
    }

    [Theory]
    [InlineData(0, "rotate-left")]
    [InlineData(66, "rotate-left")]
    [InlineData(67, "push")]
    [InlineData(132, "push")]
    [InlineData(133, "rotate-right")]
    [InlineData(199, "rotate-right")]
    public void TouchZonesInheritDialFunctionsWhenNotOverridden(int x, string expected)
    {
        DialSettings settings = new()
        {
            TouchFunctionsEnabled = true,
            RotateLeftFunction = "rotate-left",
            PressFunction = "push",
            RotateRightFunction = "rotate-right"
        };
        AdaptiveDial.ResolveTouchFunction(settings, [x, 50]).Should().Be(expected);
    }

    [Fact]
    public void TouchOverrideTakesPrecedenceAndClearingItRestoresInheritance()
    {
        DialSettings settings = new()
        {
            TouchFunctionsEnabled = true,
            RotateLeftFunction = "rotate-left",
            PressFunction = "push",
            RotateRightFunction = "rotate-right",
            TouchLeftFunction = "left-override",
            TouchMiddleFunction = "middle-override",
            TouchRightFunction = "right-override"
        };

        AdaptiveDial.ResolveTouchFunction(settings, [0, 50]).Should().Be("left-override");
        AdaptiveDial.ResolveTouchFunction(settings, [100, 50]).Should().Be("middle-override");
        AdaptiveDial.ResolveTouchFunction(settings, [199, 50]).Should().Be("right-override");
        settings.TouchMiddleFunction = " ";
        AdaptiveDial.ResolveTouchFunction(settings, [100, 50]).Should().Be("push");
        settings.PressFunction = null;
        AdaptiveDial.ResolveTouchFunction(settings, [100, 50]).Should().BeNull();
        settings.AxisMode = true;
        AdaptiveDial.ResolveTouchFunction(settings, [0, 50]).Should().Be("left-override");
    }

    [Fact]
    public void TelemetryCaptionIsOptInAndPreservesDialAssignments()
    {
        JObject raw = JObject.Parse("""
            {"rotateLeftFunction":"left","rotateRightFunction":"right","pressFunction":"push",
             "telemetryDisplayEnabled":true,"selection":"field:vehicle.state.flight.instruments.speed",
             "showLabel":false}
            """);
        DialSettings settings = raw.ToObject<DialSettings>()!;
        settings.TelemetryDisplayEnabled.Should().BeTrue();
        new DialSettings().TelemetryDisplayEnabled.Should().BeFalse();
        AdaptiveDial.ResolveRotationFunction(settings, -1).Should().Be("left");
        AdaptiveDial.ResolveRotationFunction(settings, 1).Should().Be("right");
        JObject persisted = JObject.FromObject(settings);
        persisted["selection"]!.Value<string>().Should().Be("field:vehicle.state.flight.instruments.speed");
        persisted["pressFunction"]!.Value<string>().Should().Be("push");
        SCDialActionBase.BuildTelemetryCaption(TelemetryDisplaySettings.From(raw), TelemetrySnapshot.Empty)
            .Should().Be("--");
        raw["showLabel"] = true;
        SCDialActionBase.BuildTelemetryCaption(TelemetryDisplaySettings.From(raw), TelemetrySnapshot.Empty)
            .Should().Contain("--").And.NotBe("--");
    }

    [Fact]
    public void TelemetryCaptionAppliesSelectedFieldFormattingOverrides()
    {
        JObject raw = JObject.Parse("""
            {"selection":"field:actor.vitals.heart_rate","showLabel":false,
             "fieldDisplay":{"field":"field:actor.vitals.heart_rate","precision":0,"multiplier":2,"unit":"beats"}}
            """);
        TelemetrySnapshot snapshot = TelemetrySnapshot.Empty with
        {
            Fields = new Dictionary<string, object?> { ["actor.vitals.heart_rate"] = 90f }
        };

        SCDialActionBase.BuildTelemetryCaption(TelemetryDisplaySettings.From(raw), snapshot)
            .Should().Be("180");

        raw["showLabel"] = true;
        SCDialActionBase.BuildTelemetryCaption(TelemetryDisplaySettings.From(raw), snapshot)
            .Should().Be("Heart Rate: 180");
    }

    [Fact]
    public void TelemetryCaptionIgnoresFieldOverridesForAnotherSelection()
    {
        JObject defaultSettings = JObject.Parse("""
            {"selection":"field:actor.vitals.heart_rate","showLabel":false}
            """);
        JObject otherFieldSettings = JObject.Parse("""
            {"selection":"field:actor.vitals.heart_rate","showLabel":false,
             "fieldDisplay":{"field":"field:vehicle.state.health","precision":0,"multiplier":2,"unit":"wrong"}}
            """);
        TelemetrySnapshot snapshot = TelemetrySnapshot.Empty with
        {
            Fields = new Dictionary<string, object?> { ["actor.vitals.heart_rate"] = 90f }
        };
        string expected = SCDialActionBase.BuildTelemetryCaption(
            TelemetryDisplaySettings.From(defaultSettings), snapshot);

        SCDialActionBase.BuildTelemetryCaption(TelemetryDisplaySettings.From(otherFieldSettings), snapshot)
            .Should().Be(expected);
    }

    [Fact]
    public void TelemetryCaptionIgnoresMalformedOverridesAndKeepsUnavailableValuesUnavailable()
    {
        JObject malformedSettings = JObject.Parse("""
            {"selection":"field:actor.vitals.heart_rate","showLabel":false,
             "fieldDisplay":{"field":"field:actor.vitals.heart_rate","precision":-1,"multiplier":"bad",
                             "unit":[],"numberFormat":"99"}}
            """);
        TelemetryDisplaySettings displaySettings = TelemetryDisplaySettings.From(malformedSettings);
        TelemetrySnapshot snapshot = TelemetrySnapshot.Empty with
        {
            Fields = new Dictionary<string, object?> { ["actor.vitals.heart_rate"] = 90f }
        };
        string expected = SCDialActionBase.BuildTelemetryCaption(
            TelemetryDisplaySettings.From(JObject.Parse("""
                {"selection":"field:actor.vitals.heart_rate","showLabel":false}
                """)), snapshot);

        SCDialActionBase.BuildTelemetryCaption(displaySettings, snapshot).Should().Be(expected);
        SCDialActionBase.BuildTelemetryCaption(displaySettings, TelemetrySnapshot.Empty).Should().Be("--");
    }

    private static KeybindingAction CreateAction(
        string? keyboardBinding = null,
        string? mouseBinding = null) =>
        new()
        {
            ActionName = "test_action",
            MapName = "Gameplay",
            MapLabel = "Gameplay",
            UiLabel = "Test Action",
            UiDescription = "Test Description",
            UiCategory = "Flight",
            KeyboardBinding = keyboardBinding ?? string.Empty,
            MouseBinding = mouseBinding ?? string.Empty,
            JoystickBinding = string.Empty,
            GamepadBinding = string.Empty,
            ActivationMode = ActivationMode.press
        };

    #region ResolveRotationFunction

    [Fact]
    public void ResolveRotationFunction_ReturnsRotateRight_ForPositiveTicks()
    {
        DialSettings settings = new()
        {
            RotateLeftFunction = "left_function",
            RotateRightFunction = "right_function"
        };

        string? result = AdaptiveDial.ResolveRotationFunction(settings, 3);

        result.Should().Be("right_function");
    }

    [Fact]
    public void ResolveRotationFunction_ReturnsRotateLeft_ForNegativeTicks()
    {
        DialSettings settings = new()
        {
            RotateLeftFunction = "left_function",
            RotateRightFunction = "right_function"
        };

        string? result = AdaptiveDial.ResolveRotationFunction(settings, -2);

        result.Should().Be("left_function");
    }

    [Fact]
    public void ResolveRotationFunction_ReturnsNull_ForZeroTicks()
    {
        DialSettings settings = new()
        {
            RotateLeftFunction = "left_function",
            RotateRightFunction = "right_function"
        };

        string? result = AdaptiveDial.ResolveRotationFunction(settings, 0);

        result.Should().BeNull();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(10)]
    [InlineData(int.MaxValue)]
    public void ResolveRotationFunction_ReturnsRightFunction_ForAnyPositiveTicks(int ticks)
    {
        DialSettings settings = new() { RotateRightFunction = "right" };

        string? result = AdaptiveDial.ResolveRotationFunction(settings, ticks);

        result.Should().Be("right");
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(-10)]
    [InlineData(int.MinValue)]
    public void ResolveRotationFunction_ReturnsLeftFunction_ForAnyNegativeTicks(int ticks)
    {
        DialSettings settings = new() { RotateLeftFunction = "left" };

        string? result = AdaptiveDial.ResolveRotationFunction(settings, ticks);

        result.Should().Be("left");
    }

    [Fact]
    public void ResolveRotationFunction_ReturnsNull_WhenRightFunctionIsNull_AndPositiveTicks()
    {
        DialSettings settings = new() { RotateLeftFunction = "left" };

        string? result = AdaptiveDial.ResolveRotationFunction(settings, 1);

        result.Should().BeNull();
    }

    [Fact]
    public void ResolveRotationFunction_ReturnsNull_WhenLeftFunctionIsNull_AndNegativeTicks()
    {
        DialSettings settings = new() { RotateRightFunction = "right" };

        string? result = AdaptiveDial.ResolveRotationFunction(settings, -1);

        result.Should().BeNull();
    }

    [Fact]
    public void ResolveRotationFunction_ThrowsArgumentNullException_ForNullSettings()
    {
        Action act = () => AdaptiveDial.ResolveRotationFunction(null!, 1);

        act.Should().Throw<ArgumentNullException>();
    }

    #endregion

    #region ResolveExecutableBinding

    [Fact]
    public void ResolveExecutableBinding_PrefersKeyboardBinding_WhenPresent()
    {
        KeybindingAction action = CreateAction(keyboardBinding: "f1", mouseBinding: "mouse1");

        string? result = AdaptiveDial.ResolveExecutableBinding(action);

        result.Should().Be("f1");
    }

    [Fact]
    public void ResolveExecutableBinding_ReturnsMouseButton_WhenNoKeyboardBindingExists()
    {
        KeybindingAction action = CreateAction(mouseBinding: "mouse1");

        string? result = AdaptiveDial.ResolveExecutableBinding(action);

        result.Should().Be("mouse1");
    }

    [Fact]
    public void ResolveExecutableBinding_ReturnsMouseWheel_WhenNoKeyboardBindingExists()
    {
        KeybindingAction action = CreateAction(mouseBinding: "mwheel_up");

        string? result = AdaptiveDial.ResolveExecutableBinding(action);

        result.Should().Be("mwheel_up");
    }

    [Fact]
    public void ResolveExecutableBinding_ReturnsNull_ForUnsupportedAxisBinding()
    {
        KeybindingAction action = CreateAction(mouseBinding: "maxis_x");

        string? result = AdaptiveDial.ResolveExecutableBinding(action);

        result.Should().BeNull();
    }

    [Fact]
    public void ResolveExecutableBinding_ReturnsNull_WhenNoSupportedBindingExists()
    {
        KeybindingAction action = CreateAction();

        string? result = AdaptiveDial.ResolveExecutableBinding(action);

        result.Should().BeNull();
    }

    [Theory]
    [InlineData("mouse1")]
    [InlineData("mouse2")]
    [InlineData("mouse3")]
    public void ResolveExecutableBinding_ReturnsMouseButton_ForAllMouseButtonVariants(string mouseBinding)
    {
        KeybindingAction action = CreateAction(mouseBinding: mouseBinding);

        string? result = AdaptiveDial.ResolveExecutableBinding(action);

        result.Should().Be(mouseBinding);
    }

    [Theory]
    [InlineData("mwheel_up")]
    [InlineData("mwheel_down")]
    public void ResolveExecutableBinding_ReturnsMouseWheel_ForAllWheelVariants(string mouseBinding)
    {
        KeybindingAction action = CreateAction(mouseBinding: mouseBinding);

        string? result = AdaptiveDial.ResolveExecutableBinding(action);

        result.Should().Be(mouseBinding);
    }

    [Theory]
    [InlineData("maxis_x")]
    [InlineData("maxis_y")]
    public void ResolveExecutableBinding_ReturnsNull_ForAllMouseAxisVariants(string mouseBinding)
    {
        KeybindingAction action = CreateAction(mouseBinding: mouseBinding);

        string? result = AdaptiveDial.ResolveExecutableBinding(action);

        result.Should().BeNull();
    }

    [Theory]
    [InlineData("f1")]
    [InlineData("a")]
    [InlineData("lshift+space")]
    [InlineData("lctrl+alt+f4")]
    public void ResolveExecutableBinding_ReturnsKeyboardBinding_ForVariousKeyboardCombos(string keyboardBinding)
    {
        KeybindingAction action = CreateAction(keyboardBinding: keyboardBinding);

        string? result = AdaptiveDial.ResolveExecutableBinding(action);

        result.Should().Be(keyboardBinding);
    }

    [Fact]
    public void ResolveExecutableBinding_ThrowsArgumentNullException_ForNullAction()
    {
        Action act = () => AdaptiveDial.ResolveExecutableBinding(null!);

        act.Should().Throw<ArgumentNullException>();
    }

    #endregion

    #region DialSettings

    [Fact]
    public void DialSettings_DefaultValues_AreAllNull()
    {
        DialSettings settings = new();

        settings.RotateLeftFunction.Should().BeNull();
        settings.RotateRightFunction.Should().BeNull();
        settings.PressFunction.Should().BeNull();
        settings.ClickSoundPath.Should().BeNull();
    }

    [Fact]
    public void DialSettings_SerializesAndDeserializes_UsingExpectedPropertyNames()
    {
        DialSettings settings = new()
        {
            RotateLeftFunction = "left_function",
            RotateRightFunction = "right_function",
            PressFunction = "press_function",
            ClickSoundPath = @"C:\\Audio\\click.wav"
        };

        JObject json = JObject.FromObject(settings);
        DialSettings? roundTripped = json.ToObject<DialSettings>();

        json.Value<string>("rotateLeftFunction").Should().Be("left_function");
        json.Value<string>("rotateRightFunction").Should().Be("right_function");
        json.Value<string>("pressFunction").Should().Be("press_function");
        json.Value<string>("clickSoundPath").Should().Be(@"C:\\Audio\\click.wav");
        roundTripped.Should().NotBeNull();
        roundTripped!.RotateLeftFunction.Should().Be("left_function");
        roundTripped.RotateRightFunction.Should().Be("right_function");
        roundTripped.PressFunction.Should().Be("press_function");
        roundTripped.ClickSoundPath.Should().Be(@"C:\\Audio\\click.wav");
    }

    [Fact]
    public void DialSettings_DeserializesPartialJson_LeavingMissingPropertiesNull()
    {
        JObject json = new() { ["rotateLeftFunction"] = "only_left" };

        DialSettings? settings = json.ToObject<DialSettings>();

        settings.Should().NotBeNull();
        settings!.RotateLeftFunction.Should().Be("only_left");
        settings.RotateRightFunction.Should().BeNull();
        settings.PressFunction.Should().BeNull();
        settings.ClickSoundPath.Should().BeNull();
    }

    [Fact]
    public void DialSettings_SerializesNullProperties_AsJsonNulls()
    {
        DialSettings settings = new() { RotateLeftFunction = "left" };

        JObject json = JObject.FromObject(settings);

        json["rotateLeftFunction"]!.Value<string>().Should().Be("left");
        json["rotateRightFunction"]!.Type.Should().Be(JTokenType.Null);
        json["pressFunction"]!.Type.Should().Be(JTokenType.Null);
        json["clickSoundPath"]!.Type.Should().Be(JTokenType.Null);
    }

    [Fact]
    public void DialSettings_RoundTrip_EmptyStringValues_ArePreserved()
    {
        DialSettings settings = new()
        {
            RotateLeftFunction = string.Empty,
            RotateRightFunction = string.Empty,
            PressFunction = string.Empty,
            ClickSoundPath = string.Empty
        };

        JObject json = JObject.FromObject(settings);
        DialSettings? roundTripped = json.ToObject<DialSettings>();

        roundTripped!.RotateLeftFunction.Should().Be(string.Empty);
        roundTripped.RotateRightFunction.Should().Be(string.Empty);
        roundTripped.PressFunction.Should().Be(string.Empty);
        roundTripped.ClickSoundPath.Should().Be(string.Empty);
    }

    #endregion
}
