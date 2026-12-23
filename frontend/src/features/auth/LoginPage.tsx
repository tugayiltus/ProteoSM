/**
 * @input Nothing; reads where the visitor was heading from the router state.
 * @output The sign-in form of the only open provider, or the name first and then the provider of its email domain
 *   (ADR-0063). The local admin form stays behind a link. A redirect once a session exists.
 * @position `/login`, outside the app shell.
 */
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Divider } from '@astryxdesign/core/Divider';
import { Heading } from '@astryxdesign/core/Heading';
import { HStack } from '@astryxdesign/core/HStack';
import { Link } from '@astryxdesign/core/Link';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { zodResolver } from '@hookform/resolvers/zod';
import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { useTranslation } from 'react-i18next';
import { Navigate, useLocation, useSearchParams } from 'react-router';
import { z } from 'zod';

import { describeError } from '../../shared/api/errorMessage';
import { ApiError, ERROR_CODES } from '../../shared/api/errors';
import { FormAlert } from '../../shared/feedback/FormAlert';
import { LoadingState } from '../../shared/feedback/States';
import { FormTextInput } from '../../shared/form/formFields';
import { AuthCard } from '../../shared/layout/AuthCard';
import { isLocalPath, RETURN_PARAM } from '../../shared/navigation/area';
import { ROUTES } from '../../shared/routes';
import { Icons } from '../../shared/ui/icons';

import { useLdapLogin, useLogin, useMe, useRouteSignIn, useSignInProviders, type PublicProvider, type SignInRoute } from './api';

const loginSchema = z.object({
  email: z.string().trim().min(1, ERROR_CODES.required),
  password: z.string().min(1, ERROR_CODES.required),
});

type LoginValues = z.infer<typeof loginSchema>;

const identifierSchema = z.object({ identifier: z.string().trim().min(1, ERROR_CODES.required) });

/** When the providers cannot be read, the local form still lets an admin in. */
const LOCAL_ONLY: PublicProvider[] = [{ id: '', type: 'local', displayName: '' }];
const FORM_ROWS = 3;

/** From the router state, or from the query when another entry sent the visitor here. */
function redirectTarget(state: unknown, returnParam: string | null): string {
  const from: unknown = typeof state === 'object' && state !== null && 'from' in state ? state.from : returnParam;
  return isLocalPath(from) && from !== ROUTES.login ? from : ROUTES.home;
}

const ERROR_PARAM = 'error';
const SSO_ERROR = 'sso';

const isExternal = ({ type }: PublicProvider) => type === 'entra' || type === 'oidc';

/** External sign-in leaves the SPA: the API redirects to the provider, so this is a full page load. */
const startExternal = ({ id }: PublicProvider) => window.location.assign(`/api/v1/auth/oidc/${id}/start`);

/** `provider` is the LDAP provider that checks the password; null means the local password. */
function PasswordForm({ provider, identifier = '' }: { provider: PublicProvider | null; identifier?: string }) {
  const { t } = useTranslation('auth');
  const login = useLogin();
  const ldapLogin = useLdapLogin();
  const active = provider === null ? login : ldapLogin;
  const { control, handleSubmit } = useForm<LoginValues>({ resolver: zodResolver(loginSchema), defaultValues: { email: identifier, password: '' } });
  const onSubmit = handleSubmit((values) =>
    provider === null ? login.mutate(values) : ldapLogin.mutate({ providerId: provider.id, identifier: values.email, password: values.password }),
  );
  // The directory form asks for a user name, so the shared "e-posta" text would name the wrong field.
  const isLdapWrongCredentials = provider !== null && active.error instanceof ApiError && active.error.code === ERROR_CODES.invalidCredentials;
  const errorMessage = isLdapWrongCredentials ? t('login.ldapInvalidCredentials') : active.error ? describeError(active.error) : null;
  return (
    <form noValidate onSubmit={(event) => void onSubmit(event)}>
      <VStack gap={4}>
        <FormAlert message={errorMessage} />
        {provider !== null ? (
          <FormTextInput control={control} name="email" label={t('login.identifier')} startIcon={Icons.user} autoComplete="username" description={t('login.identifierHint')} />
        ) : (
          <FormTextInput control={control} name="email" label={t('login.email')} type="email" startIcon={Icons.envelopeOpen} autoComplete="username" />
        )}
        <FormTextInput
          control={control}
          name="password"
          label={t('login.password')}
          type="password"
          startIcon={Icons.lock}
          autoComplete="current-password"
          description={t('login.lockoutHint')}
          hasAutoFocus={identifier !== ''}
        />
        <Button type="submit" label={t('login.submit')} variant="primary" width="100%" isLoading={active.isPending} />
        {provider === null && (
          <HStack hAlign="center">
            <Link href={ROUTES.forgotPassword}>{t('login.forgotLink')}</Link>
          </HStack>
        )}
      </VStack>
    </form>
  );
}

function ProviderButton({ provider, variant, onPick }: { provider: PublicProvider; variant: 'primary' | 'secondary'; onPick: (provider: PublicProvider) => void }) {
  const { t } = useTranslation('auth');
  return (
    <Button
      label={t('login.withProvider', { name: provider.displayName })}
      variant={variant}
      width="100%"
      onClick={() => (isExternal(provider) ? startExternal(provider) : onPick(provider))}
    />
  );
}

function ProviderStep({ provider, identifier }: { provider: PublicProvider; identifier?: string }) {
  if (isExternal(provider)) return <ProviderButton provider={provider} variant="primary" onPick={startExternal} />;
  return <PasswordForm key={provider.id} provider={provider.type === 'ldap' ? provider : null} identifier={identifier} />;
}

function IdentifierForm({ onRouted }: { onRouted: (identifier: string, route: SignInRoute) => void }) {
  const { t } = useTranslation('auth');
  const routing = useRouteSignIn();
  const { control, handleSubmit } = useForm({ resolver: zodResolver(identifierSchema), defaultValues: { identifier: '' } });
  const onSubmit = handleSubmit(({ identifier }) =>
    routing.mutate(identifier, {
      onSuccess: (route) => {
        onRouted(identifier, route);
        const [first, ...others] = route.providers;
        // One external provider leaves nothing to choose, so its page opens at once.
        if (route.kind === 'provider' && first !== undefined && others.length === 0 && isExternal(first)) startExternal(first);
      },
    }),
  );
  return (
    <form noValidate onSubmit={(event) => void onSubmit(event)}>
      <VStack gap={4}>
        <FormAlert message={routing.error ? describeError(routing.error) : null} />
        <FormTextInput control={control} name="identifier" label={t('login.routeIdentifier')} startIcon={Icons.user} autoComplete="username" />
        <Button type="submit" label={t('login.continue')} variant="primary" width="100%" isLoading={routing.isPending} />
      </VStack>
    </form>
  );
}

/** The step after the name: the provider of its domain with the authorised alternatives, or a choice. */
function RoutedStep({ route, identifier, onRestart }: { route: SignInRoute; identifier: string; onRestart: () => void }) {
  const { t } = useTranslation('auth');
  const [picked, setPicked] = useState<PublicProvider | null>(null);
  const current = picked ?? (route.kind === 'provider' ? (route.providers[0] ?? null) : null);
  const others = route.providers.filter((provider) => provider.id !== current?.id);
  return (
    <VStack gap={4}>
      {route.kind === 'none' && <Banner status="warning" title={t('login.noProvider')} />}
      {current === null && others.length > 0 && <Text>{t('login.choose')}</Text>}
      {current !== null && <ProviderStep provider={current} identifier={identifier} />}
      {current !== null && others.length > 0 && <Divider label={t('login.otherWays')} />}
      {others.map((provider) => (
        <ProviderButton key={provider.id} provider={provider} variant="secondary" onPick={setPicked} />
      ))}
      <HStack hAlign="center">
        <Button label={t('login.changeAccount')} variant="ghost" size="sm" onClick={onRestart} />
      </HStack>
    </VStack>
  );
}

function SignIn({ providers }: { providers: PublicProvider[] }) {
  const { t } = useTranslation('auth');
  const [routed, setRouted] = useState<{ identifier: string; route: SignInRoute } | null>(null);
  const [showLocalAdmin, setShowLocalAdmin] = useState(false);
  const [only, ...others] = providers;
  const single = others.length === 0 ? only : undefined;

  if (single?.type === 'local') return <PasswordForm provider={null} />;

  const signInStep = () => {
    if (showLocalAdmin) return <PasswordForm provider={null} />;
    if (single !== undefined) return <ProviderStep provider={single} />;
    if (routed !== null) return <RoutedStep route={routed.route} identifier={routed.identifier} onRestart={() => setRouted(null)} />;
    return <IdentifierForm onRouted={(identifier, route) => setRouted({ identifier, route })} />;
  };
  return (
    <>
      {signInStep()}
      {/* Whatever provider is open, admins keep the local way in (ADR-0063). */}
      <HStack hAlign="center">
        <Button
          label={showLocalAdmin ? t('login.back') : t('login.localAdmin')}
          variant="ghost"
          size="sm"
          onClick={() => setShowLocalAdmin((open) => !open)}
        />
      </HStack>
    </>
  );
}

export function LoginPage() {
  const { t } = useTranslation('auth');
  const me = useMe();
  const providers = useSignInProviders();
  const location = useLocation();
  const [params] = useSearchParams();

  // Single redirect point: after login the refreshed session lands here and goes where the user was heading.
  if (me.data) {
    return <Navigate to={redirectTarget(location.state, params.get(RETURN_PARAM))} replace />;
  }

  return (
    <AuthCard>
      <VStack gap={1}>
        <Heading level={1}>{t('login.title')}</Heading>
        <Text type="supporting">{t('login.subtitle')}</Text>
      </VStack>
      {params.get(ERROR_PARAM) === SSO_ERROR && <Banner status="error" title={t('login.ssoError')} />}
      {providers.isPending ? <LoadingState rows={FORM_ROWS} /> : <SignIn providers={providers.data?.length ? providers.data : LOCAL_ONLY} />}
    </AuthCard>
  );
}
