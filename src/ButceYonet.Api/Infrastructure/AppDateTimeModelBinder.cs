using System.Globalization;
using ButceYonet.Application.Application.Shared;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace ButceYonet.Api.Infrastructure;

/// <summary>
/// Query string / route / form'dan gelen DateTime ve DateTime? değerlerini uygulama duvar saatine
/// (Europe/Istanbul) çevirir. Varsayılan binder "...Z" değerlerini UTC bırakır; bu da gün sınırlarını
/// 3 saat kaydırıyordu (ör. "bu ay" 30 Kasım 21:00'de başlıyordu).
/// </summary>
public class AppDateTimeModelBinder : IModelBinder
{
    private const DateTimeStyles Styles = DateTimeStyles.RoundtripKind | DateTimeStyles.AllowWhiteSpaces;

    public Task BindModelAsync(ModelBindingContext bindingContext)
    {
        var valueResult = bindingContext.ValueProvider.GetValue(bindingContext.ModelName);
        if (valueResult == ValueProviderResult.None)
            return Task.CompletedTask;

        bindingContext.ModelState.SetModelValue(bindingContext.ModelName, valueResult);

        var raw = valueResult.FirstValue;
        if (string.IsNullOrWhiteSpace(raw))
        {
            if (!bindingContext.ModelMetadata.IsReferenceOrNullableType)
                bindingContext.ModelState.TryAddModelError(bindingContext.ModelName, $"'{bindingContext.ModelName}' is required.");
            return Task.CompletedTask;
        }

        if (!DateTime.TryParse(raw, CultureInfo.InvariantCulture, Styles, out var parsed))
        {
            bindingContext.ModelState.TryAddModelError(bindingContext.ModelName, $"'{raw}' is not a valid date.");
            return Task.CompletedTask;
        }

        bindingContext.Result = ModelBindingResult.Success(AppTime.ToLocal(parsed));
        return Task.CompletedTask;
    }
}

public class AppDateTimeModelBinderProvider : IModelBinderProvider
{
    public IModelBinder? GetBinder(ModelBinderProviderContext context)
    {
        var type = Nullable.GetUnderlyingType(context.Metadata.ModelType) ?? context.Metadata.ModelType;
        return type == typeof(DateTime) ? new AppDateTimeModelBinder() : null;
    }
}
