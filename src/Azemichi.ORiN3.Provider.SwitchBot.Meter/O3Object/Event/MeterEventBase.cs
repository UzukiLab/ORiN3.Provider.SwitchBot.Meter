using System.Text.Json;
using ORiN3.Provider.Core.Abstract;
using SwitchBot.Meter.ProviderLogic;

namespace Azemichi.ORiN3.Provider.SwitchBot.Meter.O3Object.Event;

/// <summary>
/// Event that forwards one notification source of the logic layer to <see cref="EventBase.Publish"/>.
/// The parent passes its runtime object as fromParent; option: "@Version" only. Unsubscribed on delete.
/// </summary>
public abstract class NotificationEventBase<TSource> : EventBase where TSource : class
{
    private TSource? _source;

    private protected abstract void Attach(TSource source, EventHandler<IDictionary<string, object?>> handler);

    private protected abstract void Detach(TSource source, EventHandler<IDictionary<string, object?>> handler);

    protected override async Task OnInitializingAsync(JsonElement option, bool needVersionCheck, object? fromParent, CancellationToken token)
    {
        await base.OnInitializingAsync(option, needVersionCheck, fromParent, token).ConfigureAwait(false);
        var source = fromParent as TSource
            ?? throw new InvalidOperationException($"{GetType().Name} cannot be created under this parent.");
        ProviderErrors.Run(() => NoOptions.Validate(option));
        _source = source;
        Attach(source, OnNotification);
    }

    protected override Task OnDeletingAsync(CancellationToken token)
    {
        if (_source is not null) Detach(_source, OnNotification);
        _source = null;
        return base.OnDeletingAsync(token);
    }

    private void OnNotification(object? sender, IDictionary<string, object?> payload) => Publish(payload);
}
