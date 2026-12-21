using FluentAssertions;
using Newtonsoft.Json.Linq;
using SCStreamDeck.Services.UI;

namespace Tests.Unit.Services.UI;

public sealed class SaveReferenceDialogTests
{
    [Fact]
    public void ResolveDialogTitle_UsesControlPanelLocalizationKey()
    {
        JObject messages = JObject.Parse("""
            {
              "Localization": {
                "PropertyInspector": {
                  "ControlPanel": {
                    "AgentExport": {
                      "DialogTitle": "Lokalisierter Exporttitel"
                    }
                  }
                }
              }
            }
            """);

        SaveReferenceDialog.ResolveDialogTitle(messages).Should().Be("Lokalisierter Exporttitel");
    }

    [Fact]
    public void ResolveDialogTitle_FallsBackWhenLocalizationKeyIsMissing()
    {
        SaveReferenceDialog.ResolveDialogTitle(new JObject()).Should().Be("Export Profile Reference");
    }
}
