using CleanArcStack.Application.Common.Models;

namespace CleanArcStack.Application.Features.Auth;

public static class AuthErrors
{
    public static readonly Error InvalidCredentials  = new("Auth.InvalidCredentials",  "E-posta adresi veya şifre hatalı.");
    public static readonly Error AccountLocked       = new("Auth.AccountLocked",       "Bu hesap kilitlendi. Lütfen daha sonra tekrar deneyin.");
    public static readonly Error AccountInactive     = new("Auth.AccountInactive",     "Bu hesap aktif değil. Lütfen bir yönetici ile iletişime geçin.");
    public static readonly Error EmailAlreadyExists  = new("Auth.EmailAlreadyExists",  "Bu e-posta adresiyle zaten bir hesap mevcut.");
    public static readonly Error InvalidToken        = new("Auth.InvalidToken",        "Sağlanan belirteç geçersiz.");
    public static readonly Error TokenExpired        = new("Auth.TokenExpired",        "Belirtecin süresi dolmuş.");
    public static readonly Error TokenRevoked        = new("Auth.TokenRevoked",        "Yenileme belirteci iptal edilmiş.");
    public static readonly Error InvalidApiKey       = new("Auth.InvalidApiKey",       "Sağlanan API anahtarı geçersiz veya süresi dolmuş.");
    public static readonly Error RegistrationFailed  = new("Auth.RegistrationFailed",  "Kullanıcı kaydı başarısız.");
    public static readonly Error Unauthorized        = new("Auth.Unauthorized",        "Bu işlemi gerçekleştirme yetkiniz bulunmuyor.");
    public static readonly Error UserNotFound        = new("Auth.UserNotFound",        "Kullanıcı bulunamadı.");
}

