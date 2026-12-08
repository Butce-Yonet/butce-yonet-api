using ButceYonet.Application.Domain.Entities;

namespace ButceYonet.Application.Application.Interfaces;

public interface IWrappedGenerator
{
    /// <summary>
    /// Kullanıcının yıllık özetini hesaplayıp verilen satıra yazar (kaydetmez). Satır yeniyse UserId/Year set edilmiş olmalı;
    /// yeniden hesaplamada ShareToken, ViewedAt ve NotifiedAt korunur.
    /// </summary>
    Task ComputeAsync(YearInReview target, CancellationToken cancellationToken = default);
}
