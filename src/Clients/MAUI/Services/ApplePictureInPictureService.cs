#if IOS || MACCATALYST
using System.Reflection;
using AVFoundation;
using AVKit;
using CommunityToolkit.Maui.Views;
using CoreAnimation;
using Foundation;
using K7.Clients.Shared.Interfaces;
using K7.Server.Domain.Enums;
using UIKit;
using Debug = System.Diagnostics.Debug;

namespace K7.Clients.MAUI.Services;

internal sealed class ApplePictureInPictureService : IPictureInPictureService
{
    private readonly IPlayerService _player;
    private readonly PipDelegate _delegate;
    private MediaElement? _element;
    private AVPlayerViewController? _playerViewController;
    private AVPictureInPictureController? _controller;
    private bool _active;

    public ApplePictureInPictureService(IPlayerService player)
    {
        _player = player;
        _delegate = new PipDelegate(this);
        _player.IsVisibleChanged += OnPlayerSignal;
    }

    public event Action<bool>? IsActiveChanged;

    public bool IsSupported => AVPictureInPictureController.IsPictureInPictureSupported;

    public bool IsActive => _active;

    public void Attach(MediaElement player)
    {
        if (ReferenceEquals(_element, player))
        {
            EnsureController();
            return;
        }

        if (_element is not null)
            _element.HandlerChanged -= OnHandlerChanged;

        _element = player;
        _element.HandlerChanged += OnHandlerChanged;
        EnsureController();
    }

    public bool TryEnter()
    {
        if (!IsSupported || !_player.IsVisible)
            return false;

        EnsureController();
        if (_controller is null)
            return false;

        if (_controller.PictureInPictureActive)
            return true;

        if (!_controller.PictureInPicturePossible)
            return false;

        try
        {
            _controller.StartPictureInPicture();
            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine("K7 MAUI - picture in picture enter failed: " + ex.Message);
            return false;
        }
    }

    public bool TryExit()
    {
        if (_controller is null || !_controller.PictureInPictureActive)
        {
            SetActive(false);
            return true;
        }

        try
        {
            _controller.StopPictureInPicture();
            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine("K7 MAUI - picture in picture exit failed: " + ex.Message);
            return false;
        }
    }

    internal void SetActive(bool active)
    {
        if (_active == active)
            return;

        _active = active;
        IsActiveChanged?.Invoke(active);
    }

    private void OnHandlerChanged(object? sender, EventArgs e) => EnsureController();

    private void OnPlayerSignal() => MainThread.BeginInvokeOnMainThread(() =>
    {
        if (!_player.IsVisible && _active)
            TryExit();
    });

    private void EnsureController()
    {
        var playerViewController = FindPlayerViewController(_element);
        if (playerViewController is null)
            return;

        if (ReferenceEquals(_playerViewController, playerViewController) && _controller is not null)
            return;

        _playerViewController = playerViewController;
        playerViewController.AllowsPictureInPicturePlayback = true;
        playerViewController.CanStartPictureInPictureAutomaticallyFromInline = true;

        var playerLayer = FindPlayerLayer(playerViewController.View?.Layer);
        if (playerLayer is null)
            return;

        _controller?.Dispose();
        _controller = new AVPictureInPictureController(playerLayer)
        {
            Delegate = _delegate,
            CanStartPictureInPictureAutomaticallyFromInline = true
        };
    }

    private static AVPlayerLayer? FindPlayerLayer(CALayer? layer)
    {
        if (layer is null)
            return null;

        if (layer is AVPlayerLayer playerLayer)
            return playerLayer;

        if (layer.Sublayers is null)
            return null;

        foreach (var sublayer in layer.Sublayers)
        {
            var found = FindPlayerLayer(sublayer);
            if (found is not null)
                return found;
        }

        return null;
    }

    private static AVPlayerViewController? FindPlayerViewController(MediaElement? element)
    {
        var fromHierarchy = FindInHierarchy();
        if (fromHierarchy is not null)
            return fromHierarchy;

        return FromMediaManager(element);
    }

    private static AVPlayerViewController? FindInHierarchy()
    {
        foreach (var scene in UIApplication.SharedApplication.ConnectedScenes)
        {
            if (scene is not UIWindowScene windowScene)
                continue;

            foreach (var window in windowScene.Windows)
            {
                if (window.RootViewController is null)
                    continue;

                var found = Find(window.RootViewController);
                if (found is not null)
                    return found;
            }
        }

        return null;
    }

    private static AVPlayerViewController? Find(UIViewController controller)
    {
        if (controller is AVPlayerViewController player)
            return player;

        foreach (var child in controller.ChildViewControllers)
        {
            var found = Find(child);
            if (found is not null)
                return found;
        }

        return controller.PresentedViewController is null
            ? null
            : Find(controller.PresentedViewController);
    }

    private static AVPlayerViewController? FromMediaManager(MediaElement? element)
    {
        var handler = element?.Handler;
        if (handler is null)
            return null;

        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var manager = handler.GetType().GetProperty("MediaManager", flags)?.GetValue(handler);
        if (manager is null)
            return null;

        for (var type = manager.GetType(); type is not null; type = type.BaseType)
        {
            var property = type.GetProperty("PlayerViewController", flags);
            if (property?.GetValue(manager) is AVPlayerViewController player)
                return player;
        }

        return null;
    }

    private sealed class PipDelegate : AVPictureInPictureControllerDelegate
    {
        private readonly ApplePictureInPictureService _owner;

        public PipDelegate(ApplePictureInPictureService owner) => _owner = owner;

        public override void DidStartPictureInPicture(AVPictureInPictureController pictureInPictureController) =>
            MainThread.BeginInvokeOnMainThread(() => _owner.SetActive(true));

        public override void DidStopPictureInPicture(AVPictureInPictureController pictureInPictureController) =>
            MainThread.BeginInvokeOnMainThread(() => _owner.SetActive(false));

        public override void FailedToStartPictureInPicture(
            AVPictureInPictureController pictureInPictureController,
            NSError error)
        {
            Debug.WriteLine("K7 MAUI - picture in picture failed: " + error.LocalizedDescription);
            MainThread.BeginInvokeOnMainThread(() => _owner.SetActive(false));
        }

        public override void RestoreUserInterfaceForPictureInPicture(
            AVPictureInPictureController pictureInPictureController,
            Action<bool> completionHandler) =>
            completionHandler(true);
    }
}
#endif
