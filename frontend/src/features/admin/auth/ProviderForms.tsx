/**
 * @input The provider to change, or null to create one of the given type, and the saved and dirty callbacks.
 * @output The settings form of one provider type. A stored secret is never shown, only that it exists.
 * @position New provider page and provider page.
 */
import { Button } from '@astryxdesign/core/Button';
import { Grid } from '@astryxdesign/core/Grid';
import { Heading } from '@astryxdesign/core/Heading';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { IconButton } from '@astryxdesign/core/IconButton';
import { StackItem } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { VStack } from '@astryxdesign/core/VStack';
import { zodResolver } from '@hookform/resolvers/zod';
import { useEffect, type ReactNode, type SyntheticEvent } from 'react';
import { useFieldArray, useForm, type Control } from 'react-hook-form';
import { useTranslation } from 'react-i18next';

import { applyServerErrors, describeError, isHandledByFields } from '../../../shared/api/errorMessage';
import { ERROR_CODES } from '../../../shared/api/errors';
import { FormAlert } from '../../../shared/feedback/FormAlert';
import { FormCheckbox, FormNumberInput, FormSelector, FormTextInput } from '../../../shared/form/formFields';
import { useIsPhone } from '../../../shared/list/useIsPhone';
import { Icons } from '../../../shared/ui/icons';

import { useSaveProvider, type AuthProvider, type AuthProviderType } from './api';
import {
  DEFAULT_PORTS,
  entraSchema,
  entraValues,
  LDAP_SECURITIES,
  ldapSchema,
  ldapValues,
  MAX_SERVERS,
  oidcSchema,
  oidcValues,
  toEntraInput,
  toLdapInput,
  toOidcInput,
  type LdapValues,
} from './providerSchemas';

const CODE_FIELDS = { [ERROR_CODES.authProviderNameTaken]: 'displayName' } as const;
const ENTRA_FIELDS = ['displayName', 'tenantId', 'clientId', 'clientSecret'] as const;
const LDAP_MAPPING = ['usernameAttribute', 'emailAttribute', 'firstNameAttribute', 'lastNameAttribute', 'uniqueIdAttribute'] as const;
const LDAP_FIELDS = ['displayName', 'security', 'baseDn', 'bindDn', 'bindPassword', 'userFilter', 'timeoutSeconds', ...LDAP_MAPPING] as const;
const OIDC_MAPPING = ['usernameClaim', 'emailClaim', 'firstNameClaim', 'lastNameClaim'] as const;
const OIDC_FIELDS = ['displayName', 'authority', 'discoveryUrl', 'clientId', 'clientSecret', 'scopes', 'requireVerifiedEmail', ...OIDC_MAPPING] as const;
const COLUMNS = { minWidth: 220 } as const;

export interface ProviderFormProps {
  provider: AuthProvider | null;
  onSaved: (provider: AuthProvider) => void;
  onDirtyChange: (isDirty: boolean) => void;
}

function useReportDirty(isDirty: boolean, onDirtyChange: (isDirty: boolean) => void) {
  // Synchronizes the page around the form: its leave guard and its test button.
  useEffect(() => onDirtyChange(isDirty), [isDirty, onDirtyChange]);
}

const useSecretHint = (isStored: boolean | undefined) => {
  const { t } = useTranslation('admin');
  return isStored === true ? t('identityProviders.secretStored') : t('identityProviders.secretMissing');
};

interface FormFrameProps {
  isNew: boolean;
  isPending: boolean;
  /** A save error that no field shows. */
  alert: string | null;
  onSubmit: (event: SyntheticEvent) => Promise<void>;
  children: ReactNode;
}

function FormFrame({ isNew, isPending, alert, onSubmit, children }: FormFrameProps) {
  const { t: tc } = useTranslation();
  return (
    <form noValidate onSubmit={(event) => void onSubmit(event)}>
      <VStack gap={4}>
        <FormAlert message={alert} />
        {children}
        <HStack>
          <Button type="submit" label={isNew ? tc('actions.create') : tc('actions.save')} variant="primary" isLoading={isPending} />
        </HStack>
      </VStack>
    </form>
  );
}

function RedirectUri({ uri }: { uri: string | null | undefined }) {
  const { t } = useTranslation('admin');
  const { t: tc } = useTranslation();
  const isPhone = useIsPhone();
  if (uri === null || uri === undefined) return null;
  const field = <TextInput label={t('identityProviders.fields.redirectUri')} value={uri} isReadOnly />;
  const copy = <Button label={tc('actions.copy')} variant="ghost" onClick={() => void navigator.clipboard.writeText(uri)} />;
  return isPhone ? (
    <VStack gap={2}>
      {field}
      {copy}
    </VStack>
  ) : (
    <HStack gap={2} vAlign="end">
      <StackItem size="fill">{field}</StackItem>
      {copy}
    </HStack>
  );
}

function LdapServers({ control, defaultPort }: { control: Control<LdapValues>; defaultPort: () => number }) {
  const { t } = useTranslation('admin');
  const { fields, append, remove } = useFieldArray({ control, name: 'servers' });
  return (
    <VStack gap={2}>
      {fields.map((field, index) => {
        const number = index + 1;
        return (
          <HStack key={field.id} gap={2} vAlign="end" wrap="wrap">
            <StackItem size="fill">
              <FormTextInput control={control} name={`servers.${index}.host`} label={t('identityProviders.fields.server', { number })} autoComplete="off" isRequired />
            </StackItem>
            <FormNumberInput control={control} name={`servers.${index}.port`} label={t('identityProviders.fields.port', { number })} />
            {fields.length > 1 && (
              <IconButton label={t('identityProviders.fields.removeServer', { number })} icon={<Icon icon={Icons.close} />} variant="ghost" onClick={() => remove(index)} />
            )}
          </HStack>
        );
      })}
      <Text type="supporting">{t('identityProviders.fields.serversHint')}</Text>
      {fields.length < MAX_SERVERS && (
        <HStack>
          <Button label={t('identityProviders.fields.addServer')} variant="secondary" size="sm" onClick={() => append({ host: '', port: defaultPort() })} />
        </HStack>
      )}
    </VStack>
  );
}

function LdapForm({ provider, onSaved, onDirtyChange }: ProviderFormProps) {
  const { t } = useTranslation('admin');
  const save = useSaveProvider(provider);
  const { control, handleSubmit, reset, setError, getValues, setValue, formState } = useForm({ resolver: zodResolver(ldapSchema), defaultValues: ldapValues(provider) });
  useReportDirty(formState.isDirty, onDirtyChange);
  const onSubmit = handleSubmit((values) =>
    save.mutate(
      { type: 'ldap', input: toLdapInput(values) },
      {
        onSuccess: (saved) => {
          reset({ ...values, bindPassword: '' });
          onSaved(saved);
        },
        onError: (error) => applyServerErrors(error, setError, LDAP_FIELDS, CODE_FIELDS),
      },
    ),
  );
  // A port that was typed by hand stays; only the other protocol's usual port follows the choice.
  const followSecurity = (security: string) => {
    const [from, to] = security === 'ldaps' ? [DEFAULT_PORTS.start_tls, DEFAULT_PORTS.ldaps] : [DEFAULT_PORTS.ldaps, DEFAULT_PORTS.start_tls];
    getValues('servers').forEach((server, index) => {
      if (server.port === from) setValue(`servers.${index}.port`, to, { shouldDirty: true });
    });
  };
  const alert = save.error && !isHandledByFields(save.error, LDAP_FIELDS, CODE_FIELDS) ? describeError(save.error) : null;
  return (
    <FormFrame isNew={provider === null} isPending={save.isPending} alert={alert} onSubmit={onSubmit}>
      <FormTextInput control={control} name="displayName" label={t('identityProviders.fields.displayName')} description={t('identityProviders.fields.displayNameHint')} autoComplete="off" isRequired />
      <FormSelector
        control={control}
        name="security"
        label={t('identityProviders.fields.security')}
        options={LDAP_SECURITIES.map((value) => ({ value, label: t(`identityProviders.security.${value}`) }))}
        onValueChange={followSecurity}
      />
      <LdapServers control={control} defaultPort={() => DEFAULT_PORTS[getValues('security')]} />
      <FormTextInput control={control} name="baseDn" label={t('identityProviders.fields.baseDn')} autoComplete="off" isRequired />
      <FormTextInput control={control} name="bindDn" label={t('identityProviders.fields.bindDn')} autoComplete="off" isRequired />
      <FormTextInput
        control={control}
        name="bindPassword"
        label={t('identityProviders.fields.bindPassword')}
        description={useSecretHint(provider?.ldap?.hasBindPassword)}
        type="password"
        autoComplete="new-password"
      />
      <FormTextInput control={control} name="userFilter" label={t('identityProviders.fields.userFilter')} description={t('identityProviders.fields.userFilterHint')} autoComplete="off" />
      <FormNumberInput control={control} name="timeoutSeconds" label={t('identityProviders.fields.timeoutSeconds')} />
      <Heading level={3}>{t('identityProviders.fields.mapping')}</Heading>
      <Grid columns={COLUMNS} gap={4}>
        {LDAP_MAPPING.map((name) => (
          <FormTextInput key={name} control={control} name={name} label={t(`identityProviders.fields.${name}`)} autoComplete="off" isRequired />
        ))}
      </Grid>
    </FormFrame>
  );
}

function EntraForm({ provider, onSaved, onDirtyChange }: ProviderFormProps) {
  const { t } = useTranslation('admin');
  const save = useSaveProvider(provider);
  const { control, handleSubmit, reset, setError, formState } = useForm({ resolver: zodResolver(entraSchema), defaultValues: entraValues(provider) });
  useReportDirty(formState.isDirty, onDirtyChange);
  const onSubmit = handleSubmit((values) =>
    save.mutate(
      { type: 'entra', input: toEntraInput(values) },
      {
        onSuccess: (saved) => {
          reset({ ...values, clientSecret: '' });
          onSaved(saved);
        },
        onError: (error) => applyServerErrors(error, setError, ENTRA_FIELDS, CODE_FIELDS),
      },
    ),
  );
  const alert = save.error && !isHandledByFields(save.error, ENTRA_FIELDS, CODE_FIELDS) ? describeError(save.error) : null;
  return (
    <FormFrame isNew={provider === null} isPending={save.isPending} alert={alert} onSubmit={onSubmit}>
      <FormTextInput control={control} name="displayName" label={t('identityProviders.fields.displayName')} description={t('identityProviders.fields.displayNameHint')} autoComplete="off" isRequired />
      <FormTextInput control={control} name="tenantId" label={t('identityProviders.fields.tenantId')} autoComplete="off" isRequired />
      <FormTextInput control={control} name="clientId" label={t('identityProviders.fields.clientId')} autoComplete="off" isRequired />
      <FormTextInput
        control={control}
        name="clientSecret"
        label={t('identityProviders.fields.clientSecret')}
        description={useSecretHint(provider?.entra?.hasClientSecret)}
        type="password"
        autoComplete="new-password"
      />
      <RedirectUri uri={provider?.redirectUri} />
    </FormFrame>
  );
}

function OidcForm({ provider, onSaved, onDirtyChange }: ProviderFormProps) {
  const { t } = useTranslation('admin');
  const save = useSaveProvider(provider);
  const { control, handleSubmit, reset, setError, formState } = useForm({ resolver: zodResolver(oidcSchema), defaultValues: oidcValues(provider) });
  useReportDirty(formState.isDirty, onDirtyChange);
  const onSubmit = handleSubmit((values) =>
    save.mutate(
      { type: 'oidc', input: toOidcInput(values) },
      {
        onSuccess: (saved) => {
          reset({ ...values, clientSecret: '' });
          onSaved(saved);
        },
        onError: (error) => applyServerErrors(error, setError, OIDC_FIELDS, CODE_FIELDS),
      },
    ),
  );
  const alert = save.error && !isHandledByFields(save.error, OIDC_FIELDS, CODE_FIELDS) ? describeError(save.error) : null;
  return (
    <FormFrame isNew={provider === null} isPending={save.isPending} alert={alert} onSubmit={onSubmit}>
      <FormTextInput control={control} name="displayName" label={t('identityProviders.fields.displayName')} description={t('identityProviders.fields.displayNameHint')} autoComplete="off" isRequired />
      <FormTextInput control={control} name="authority" label={t('identityProviders.fields.authority')} description={t('identityProviders.fields.authorityHint')} autoComplete="off" isRequired />
      <FormTextInput control={control} name="discoveryUrl" label={t('identityProviders.fields.discoveryUrl')} description={t('identityProviders.fields.discoveryUrlHint')} autoComplete="off" />
      <FormTextInput control={control} name="clientId" label={t('identityProviders.fields.clientId')} autoComplete="off" isRequired />
      <FormTextInput
        control={control}
        name="clientSecret"
        label={t('identityProviders.fields.clientSecret')}
        description={useSecretHint(provider?.oidc?.hasClientSecret)}
        type="password"
        autoComplete="new-password"
      />
      <FormTextInput control={control} name="scopes" label={t('identityProviders.fields.scopes')} description={t('identityProviders.fields.scopesHint')} autoComplete="off" isRequired />
      <FormCheckbox control={control} name="requireVerifiedEmail" label={t('identityProviders.fields.requireVerifiedEmail')} />
      <RedirectUri uri={provider?.redirectUri} />
      <Heading level={3}>{t('identityProviders.fields.mapping')}</Heading>
      <Grid columns={COLUMNS} gap={4}>
        {OIDC_MAPPING.map((name) => (
          <FormTextInput key={name} control={control} name={name} label={t(`identityProviders.fields.${name}`)} autoComplete="off" isRequired />
        ))}
      </Grid>
    </FormFrame>
  );
}

const FORMS = { ldap: LdapForm, entra: EntraForm, oidc: OidcForm } as const;
export type ConfigurableType = Exclude<AuthProviderType, 'local'>;

export function ProviderForm({ type, ...props }: ProviderFormProps & { type: ConfigurableType }) {
  const Form = FORMS[type];
  return <Form {...props} />;
}
