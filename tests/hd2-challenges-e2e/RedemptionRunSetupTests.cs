using System.Text.RegularExpressions;
using Hd2Challenges.Models;
using Microsoft.Playwright;
using Xunit;

namespace Hd2Challenges.EndToEnd.Tests;

[Collection(WarpathWebAppCollection.Name)]
public sealed class RedemptionRunSetupTests(WarpathWebAppFixture webApp) : RedemptionPageTest(webApp)
{
    [Fact]
    public async Task ActionNamesContainTheirVisibleLabels()
    {
        await OpenSetupAsync();
        await Expect(Page.GetByText("Save Slots", new() { Exact = true })).ToHaveAccessibleNameAsync("Save Slots");
        await Expect(BeginRunButton).ToHaveTextAsync("Begin Run");
        await BeginRunButton.ClickAsync();

        string[] labels =
        [
            "Save Slots", "Run Settings", "Download Summary", "Start New Run",
            "Mission Complete", "Mission Failed", "Banned Items", "Equipment", "Boosters"
        ];
        foreach (string label in labels)
        {
            ILocator button = Page.GetByRole(AriaRole.Button, new()
            {
                NameRegex = new Regex(Regex.Escape(label), RegexOptions.IgnoreCase)
            });
            await Expect(button).ToHaveTextAsync(label);
        }
    }

    [Fact]
    public async Task EquipmentStartsExpanded()
    {
        await StartRunAsync();
        ILocator toggle = Page.GetByRole(AriaRole.Button, new() { Name = "Toggle acquired equipment", Exact = true });
        ILocator equipment = Page.GetByRole(AriaRole.Region, new() { Name = "Acquired equipment", Exact = true });

        await Expect(toggle).ToHaveAttributeAsync("aria-expanded", "true");
        await Expect(equipment).ToBeVisibleAsync();
    }

    [Theory]
    [InlineData("normal")]
    [InlineData("solo")]
    [InlineData("quick")]
    [InlineData("super")]
    [InlineData("supersolo")]
    public async Task SelectedDifficultyIsShownInRunSettings(string difficultyId)
    {
        await OpenSetupAsync();
        RedemptionDifficulty difficulty = RedemptionCatalog.GetDifficulty(difficultyId);
        ItemSet expectedItems = RedemptionCatalog.GetStarterItems(difficulty, Catalog.GetAllWarbonds());
        string initialDifficulty = await Page.GetByLabel("Select campaign difficulty").InputValueAsync();
        string[] initialItemIds = await ItemGrids.StartingLoadoutPreview.GetItemIdsAsync();

        await Page.GetByLabel("Select campaign difficulty").SelectOptionAsync(difficulty.Id);
        string[] updatedItemIds = await ItemGrids.StartingLoadoutPreview.GetItemIdsAsync();
        if(difficultyId != initialDifficulty)
        {
            await Expect(Page.GetByRole(AriaRole.Status, new() { Name = $"{difficulty.DisplayName} loadout preview updated." })).ToBeVisibleAsync();
            Assert.False(initialItemIds.SequenceEqual(updatedItemIds, StringComparer.OrdinalIgnoreCase));
        }
        else
        {
            Assert.True(initialItemIds.SequenceEqual(updatedItemIds, StringComparer.OrdinalIgnoreCase));
        }
        await ItemGrids.StartingLoadoutPreview.AssertMatchesItemsAsync(expectedItems);

        await BeginRunButton.ClickAsync();
        await Expect(Page.GetByText(difficulty.DisplayName, new() { Exact = true })).ToBeVisibleAsync();

        await Modals.RunSettings.OpenAsync();
        await Expect(Modals.RunSettings.Dialog).ToContainTextAsync(difficulty.DisplayName);
    }

    [Fact]
    public async Task RunSettingsAllowsAddingWarbond()
    {
        await OpenSetupAsync();
        Warbond warbond = Catalog.GetAllWarbonds().First(candidate => !candidate.AlwaysEnabled);
        ILocator setupCard = Page.GetByRole(AriaRole.Button, new() { Name = $"Warbond: {warbond.DisplayName}", Exact = true });
        await setupCard.ClickAsync();
        await BeginRunButton.ClickAsync();
        await Modals.RunSettings.OpenAsync();
        ILocator availableCard = Modals.RunSettings.Dialog.GetByRole(
            AriaRole.Button, new() { Name = $"Warbond: {warbond.DisplayName}", Exact = true });

        await availableCard.ClickAsync();

        ILocator saveSettingsButton = Modals.RunSettings.Dialog.GetByRole(
            AriaRole.Button, new() { Name = "Save Settings", Exact = true });
        await Expect(saveSettingsButton).ToBeEnabledAsync();
        await saveSettingsButton.ClickAsync();

        ILocator selectedCard = Modals.RunSettings.Dialog.Locator(".warbond-card-selected")
            .Filter(new() { HasText = warbond.DisplayName });
        await Expect(Modals.RunSettings.Dialog).ToBeHiddenAsync();
        await Page.ReloadAsync();
        await Modals.RunSettings.OpenAsync();
        await Expect(selectedCard).ToBeVisibleAsync();
    }

    [Fact]
    public async Task RunSettingsAllowsUncheckingUncommittedWarbond()
    {
        await OpenSetupAsync();
        Warbond warbond = Catalog.GetAllWarbonds().First(candidate => !candidate.AlwaysEnabled);
        await Page.GetByRole(AriaRole.Button, new() { Name = $"Warbond: {warbond.DisplayName}", Exact = true }).ClickAsync();
        await BeginRunButton.ClickAsync();
        await Modals.RunSettings.OpenAsync();

        ILocator availableCard = Modals.RunSettings.Dialog.GetByRole(
            AriaRole.Button, new() { Name = $"Warbond: {warbond.DisplayName}", Exact = true });
        ILocator saveSettingsButton = Modals.RunSettings.Dialog.GetByRole(
            AriaRole.Button, new() { Name = "Save Settings", Exact = true });
        await availableCard.ClickAsync();
        await Expect(saveSettingsButton).ToBeEnabledAsync();

        await availableCard.ClickAsync();

        await Expect(saveSettingsButton).ToBeDisabledAsync();
        await Expect(availableCard).ToHaveAttributeAsync("aria-pressed", "false");
    }

    [Fact]
    public async Task StartingNewRunReturnsToTheSetupScreen()
    {
        await StartRunAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = "Start New Run", Exact = true }).ClickAsync();

        await Expect(BeginRunButton).ToBeVisibleAsync();
        await Expect(Modals.MissionComplete.OpenButton).ToHaveCountAsync(0);
    }
}
