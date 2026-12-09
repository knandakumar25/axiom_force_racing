"""URLs under `/api/auth/`. Each path works with or without its trailing slash."""
from django.urls import re_path

from . import browser, onboarding, views


def p(route, view):
    """`route` with an optional trailing slash, as the Express router accepted both."""
    return re_path(rf'^{route}/?$', view.as_view())


urlpatterns = [
    p('register', views.RegisterView),
    p('login', views.LoginView),
    p('token/refresh', views.TokenRefreshView),
    p('profile', views.ProfileView),
    p('profile/email-code', views.EmailChangeCodeView),
    p('2fa/enable', views.TwoFactorEnableView),
    p('2fa/verify-enable', views.TwoFactorVerifyEnableView),
    p('2fa/disable-request', views.TwoFactorDisableRequestView),
    p('2fa/disable', views.TwoFactorDisableView),
    p('2fa/verify-login', views.TwoFactorVerifyLoginView),
    p('account/delete-request', views.AccountDeleteRequestView),
    p('account/delete', views.AccountDeleteView),
    p('countries', views.CountriesView),
    p('countries/basic', views.BasicCountriesView),
    p('browser-start', browser.BrowserStartView),
    p('browser-confirm', browser.BrowserConfirmView),
    p('browser-poll', browser.BrowserPollView),
    p('browser-cancel', browser.BrowserCancelView),
    p('onboarding/start', onboarding.OnboardingStartView),
    p('onboarding/validate-token', onboarding.OnboardingValidateTokenView),
    p('onboarding/complete', onboarding.OnboardingCompleteView),
]
