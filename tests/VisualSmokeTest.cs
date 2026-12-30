using System;
using System.IO;
using System.Threading.Tasks;
using Godot;

public partial class VisualSmokeTest : Node
{
    private const int ScreenshotSettleFrames = 4;
    private const int HostStartTimeoutMilliseconds = 5_000;

    public override void _Ready()
    {
        Callable.From(RunTest).CallDeferred();
    }

    private async void RunTest()
    {
        try
        {
            Main main = GetNode<Main>("Main");
            NetworkConnection networkConnection = main.GetNode<NetworkConnection>("NetworkConnection");
            Button hostButton = main.GetNode<Button>(
                "CanvasLayer/SessionPanel/Layout/HostButton");
            Button joinButton = main.GetNode<Button>(
                "CanvasLayer/SessionPanel/Layout/JoinButton");
            Button backButton = main.GetNode<Button>(
                "CanvasLayer/SessionPanel/Layout/DisconnectButton");
            LineEdit addressInput = main.GetNode<LineEdit>(
                "CanvasLayer/SessionPanel/Layout/AddressInput");
            OptionButton joinRoleOption = main.GetNode<OptionButton>(
                "CanvasLayer/SessionPanel/Layout/JoinRoleOption");
            Label sessionStatus = main.GetNode<Label>(
                "CanvasLayer/SessionPanel/Layout/SessionStatus");
            PanelContainer sessionPanel = main.GetNode<PanelContainer>(
                "CanvasLayer/SessionPanel");
            PanelContainer matchHud = main.GetNode<PanelContainer>("CanvasLayer/MatchHud");
            Label matchHealth = main.GetNode<Label>("CanvasLayer/MatchHud/Layout/HealthLabel");
            PanelContainer inventoryBar = main.GetNode<PanelContainer>("CanvasLayer/InventoryBar");
            Label inventoryLabel = main.GetNode<Label>("CanvasLayer/InventoryBar/ItemsLabel");
            ColorRect escapeBackdrop = main.GetNode<ColorRect>("CanvasLayer/EscapeBackdrop");
            PanelContainer escapeMenu = main.GetNode<PanelContainer>("CanvasLayer/EscapeMenu");
            Button resumeButton = main.GetNode<Button>("CanvasLayer/EscapeMenu/Layout/ResumeButton");
            Button endMatchButton = main.GetNode<Button>("CanvasLayer/EscapeMenu/Layout/EndMatchButton");
            Control spectatorMenuControls = main.GetNode<Control>(
                "CanvasLayer/EscapeMenu/Layout/SpectatorControls");
            Node spawnedCharacters = main.GetNode<Node>("TestArena/SpawnedCharacters");
            Button leaveRoomButton = main.GetNode<Button>("CanvasLayer/EscapeMenu/Layout/LeaveRoomButton");
            RoomLobby roomLobby = main.GetNode<RoomLobby>("RoomLobby");
            PanelContainer lobbyPanel = main.GetNode<PanelContainer>(
                "RoomLobby/LobbyPanel");
            Label configurationSummary = main.GetNode<Label>(
                "RoomLobby/LobbyPanel/Layout/Configuration/Summary");
            Control configurationEditor = main.GetNode<Control>(
                "RoomLobby/LobbyPanel/Layout/Configuration/Editor");
            Control teams = main.GetNode<Control>("RoomLobby/LobbyPanel/Layout/Teams");
            Control spectators = main.GetNode<Control>("RoomLobby/LobbyPanel/Layout/Spectators");
            Control roleControls = main.GetNode<Control>("RoomLobby/LobbyPanel/Layout/RoleControls");
            Control hostActions = main.GetNode<Control>(
                "RoomLobby/LobbyPanel/Layout/Actions/HostActions");
            Button editSettingsButton = main.GetNode<Button>(
                "RoomLobby/LobbyPanel/Layout/Actions/SettingsActions/EditConfigButton");
            SpinBox roundTimeInput = main.GetNode<SpinBox>(
                "RoomLobby/LobbyPanel/Layout/Configuration/Editor/RoundTimeInput");
            Button applySettingsButton = main.GetNode<Button>(
                "RoomLobby/LobbyPanel/Layout/Actions/SettingsActions/ApplyConfigButton");
            Button cancelSettingsButton = main.GetNode<Button>(
                "RoomLobby/LobbyPanel/Layout/Actions/SettingsActions/CancelConfigButton");
            Button lineupLockButton = main.GetNode<Button>(
                "RoomLobby/LobbyPanel/Layout/Actions/HostActions/RoomActions/LineupLockButton");
            Button configLockButton = main.GetNode<Button>(
                "RoomLobby/LobbyPanel/Layout/Actions/HostActions/RoomActions/ConfigLockButton");
            Button startMatchButton = main.GetNode<Button>(
                "RoomLobby/LobbyPanel/Layout/Actions/HostActions/MatchActions/StartMatchButton");

            await WaitForFrames(ScreenshotSettleFrames);
            if (addressInput.Visible || joinRoleOption.Visible || !hostButton.Visible
                || !joinButton.Visible || backButton.Visible
                || matchHud.Visible || escapeBackdrop.Visible || escapeMenu.Visible)
            {
                throw new InvalidOperationException(
                    "Disconnected view must show Host/Join only; address, role and Back must be hidden.");
            }

            CaptureScreenshot("01-main-disconnected");

            joinButton.EmitSignal(BaseButton.SignalName.Pressed);
            await WaitForFrames(1);
            if (!addressInput.Visible || !joinRoleOption.Visible || hostButton.Visible
                || !backButton.Visible
                || joinButton.Text != "Connect" || backButton.Text != "Back")
            {
                throw new InvalidOperationException(
                    "Join view did not reveal only address, role, Connect and Back.");
            }

            await WaitForFrames(ScreenshotSettleFrames);
            CaptureScreenshot("02-main-join-form");

            backButton.EmitSignal(BaseButton.SignalName.Pressed);
            await WaitForFrames(1);
            if (addressInput.Visible || joinRoleOption.Visible || !hostButton.Visible
                || !joinButton.Visible || backButton.Visible)
            {
                throw new InvalidOperationException(
                    "Back did not restore the compact disconnected view.");
            }

            hostButton.EmitSignal(BaseButton.SignalName.Pressed);
            ulong hostDeadline = Time.GetTicksMsec() + HostStartTimeoutMilliseconds;
            while ((!networkConnection.IsServer || !lobbyPanel.Visible)
                && Time.GetTicksMsec() < hostDeadline)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }

            if (!networkConnection.IsServer || !lobbyPanel.Visible)
            {
                throw new InvalidOperationException(
                    $"Host did not reach the visible Lobby state. Status: {sessionStatus.Text}");
            }

            if (!configurationSummary.Visible || configurationEditor.Visible
                || !teams.Visible || !spectators.Visible || !editSettingsButton.Visible
               
                || applySettingsButton.Visible || cancelSettingsButton.Visible)
            {
                throw new InvalidOperationException(
                    "Lobby overview must show its summary and lineup, with the settings editor closed.");
            }

            await WaitForFrames(ScreenshotSettleFrames);
            CaptureScreenshot("03-host-room-lobby");

            editSettingsButton.EmitSignal(BaseButton.SignalName.Pressed);
            await WaitForFrames(1);
            if (!configurationEditor.Visible || configurationSummary.Visible
                || teams.Visible || spectators.Visible || roleControls.Visible
                || !applySettingsButton.Visible || !cancelSettingsButton.Visible
                || hostActions.IsVisibleInTree()
                || lineupLockButton.IsVisibleInTree()
                || configLockButton.IsVisibleInTree()
                || startMatchButton.IsVisibleInTree())
            {
                throw new InvalidOperationException(
                    "Settings edit view must hide lineup, spectators, role and unrelated host actions.");
            }

            await WaitForFrames(ScreenshotSettleFrames);
            CaptureScreenshot("04-host-settings-editor");

            roundTimeInput.Value = 150;
            cancelSettingsButton.EmitSignal(BaseButton.SignalName.Pressed);
            await WaitForFrames(1);
            if (configurationEditor.Visible || !configurationSummary.Visible
                || !teams.Visible || !spectators.Visible || !editSettingsButton.Visible
                || roundTimeInput.Value != 120)
            {
                throw new InvalidOperationException(
                    "Cancel did not restore the lobby overview and authoritative round time.");
            }

            editSettingsButton.EmitSignal(BaseButton.SignalName.Pressed);
            await WaitForFrames(1);
            roundTimeInput.Value = 135;
            applySettingsButton.EmitSignal(BaseButton.SignalName.Pressed);
            await WaitForFrames(2);
            if (configurationEditor.Visible || !configurationSummary.Visible
                || !configurationSummary.Text.Contains("135s / round", StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    "A valid Apply did not close the editor and publish the updated room summary.");
            }

            await WaitForFrames(ScreenshotSettleFrames);
            CaptureScreenshot("05-room-settings-applied");

            lineupLockButton.EmitSignal(BaseButton.SignalName.Pressed);
            await WaitForFrames(1);
            if (!startMatchButton.Visible || startMatchButton.Disabled)
            {
                throw new InvalidOperationException(
                    "Locking the single-player visual test lineup did not enable Start Match.");
            }

            startMatchButton.EmitSignal(BaseButton.SignalName.Pressed);
            await WaitForFrames(2);
            CharacterController localCharacter = spawnedCharacters.GetChild(0) as CharacterController
                ?? throw new InvalidOperationException("Visual Match did not spawn its local Player.");
            Label overheadHealth = localCharacter.GetNode<Label>("Avatar/HealthLabel");
            if (!roomLobby.IsMatchActive || sessionPanel.Visible || lobbyPanel.Visible
                || !matchHud.Visible
                || matchHealth.Text != $"HP {localCharacter.MaximumHealth}/{localCharacter.MaximumHealth}"
                || localCharacter.MaximumHealth != 100
                || !inventoryBar.Visible
                || localCharacter.Inventory.UsedSlots != 2
                || !inventoryLabel.Text.Contains("[1] Pistol", StringComparison.Ordinal)
                || !inventoryLabel.Text.Contains("[2] Dagger", StringComparison.Ordinal)
                || overheadHealth.Visible || escapeBackdrop.Visible || escapeMenu.Visible)
            {
                throw new InvalidOperationException(
                    "Match view must hide room/session UI and show only the local HP HUD.");
            }

            await WaitForFrames(ScreenshotSettleFrames);
            CaptureScreenshot("06-match-minimal-hud");

            main.GetNode<CharacterInventoryNetwork>("CharacterInventoryNetwork")
                .SubmitSelection(localCharacter, "starting_dagger");
            await WaitForFrames(2);
            if (localCharacter.Inventory.SelectedItemInstanceId != "starting_dagger"
                || !inventoryLabel.Text.Contains("▶ [2] Dagger", StringComparison.Ordinal)
                || !localCharacter.IsSelectedWeaponMelee)
            {
                throw new InvalidOperationException("Selecting Dagger did not activate the melee action and update the HUD.");
            }

            main._UnhandledInput(new InputEventKey
            {
                Keycode = Key.Escape,
                Pressed = true
            });
            await WaitForFrames(1);
            if (!escapeBackdrop.Visible || !escapeMenu.Visible
                || !endMatchButton.Visible || spectatorMenuControls.Visible
                || !matchHud.Visible || GetTree().Paused)
            {
                throw new InvalidOperationException(
                    "Escape must open a local menu without pausing the online Match.");
            }

            await WaitForFrames(ScreenshotSettleFrames);
            CaptureScreenshot("07-match-escape-menu");

            resumeButton.EmitSignal(BaseButton.SignalName.Pressed);
            await WaitForFrames(1);
            if (escapeBackdrop.Visible || escapeMenu.Visible)
            {
                throw new InvalidOperationException("Continue did not close the Escape menu.");
            }

            main._UnhandledInput(new InputEventKey
            {
                Keycode = Key.Escape,
                Pressed = true
            });
            await WaitForFrames(1);
            leaveRoomButton.EmitSignal(BaseButton.SignalName.Pressed);
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

            if (networkConnection.State != NetworkConnection.ConnectionState.Disconnected
                || roomLobby.IsMatchActive
                || escapeMenu.Visible)
            {
                throw new InvalidOperationException(
                    "Leave room did not close the Escape menu and disconnect the hosted session.");
            }

            GD.Print("VISUAL_SMOKE_PASS: connection, lobby settings, minimal Match HUD, Escape menu, Resume and Leave room captured.");
            GetTree().Quit();
        }
        catch (Exception exception)
        {
            GD.PushError($"VISUAL_SMOKE_FAIL: {exception}");
            GetTree().Quit(1);
        }
    }

    private async Task WaitForFrames(int frameCount)
    {
        for (int frame = 0; frame < frameCount; frame++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }

    private void CaptureScreenshot(string name)
    {
        string outputDirectory = System.Environment.GetEnvironmentVariable(
            "ONLINEGAME_SCREENSHOT_DIR") ?? string.Empty;
        if (string.IsNullOrWhiteSpace(outputDirectory))
        {
            throw new InvalidOperationException(
                "ONLINEGAME_SCREENSHOT_DIR must point to the screenshot output directory.");
        }

        Directory.CreateDirectory(outputDirectory);

        Image image = GetViewport().GetTexture().GetImage();
        if (image.IsEmpty() || image.GetWidth() < 640 || image.GetHeight() < 360)
        {
            throw new InvalidOperationException(
                $"Viewport image is empty or unexpectedly small: {image.GetWidth()}x{image.GetHeight()}.");
        }

        string outputPath = Path.GetFullPath(Path.Combine(outputDirectory, $"{name}.png"));
        Error saveResult = image.SavePng(outputPath);
        if (saveResult != Error.Ok)
        {
            throw new InvalidOperationException(
                $"Could not save screenshot {outputPath}: {saveResult}.");
        }

        FileInfo screenshot = new(outputPath);
        if (!screenshot.Exists || screenshot.Length < 1_024)
        {
            throw new InvalidOperationException(
                $"Screenshot file is missing or unexpectedly small: {outputPath}.");
        }

        GD.Print($"VISUAL_SMOKE_SCREENSHOT: {outputPath} ({image.GetWidth()}x{image.GetHeight()}).");
    }
}
