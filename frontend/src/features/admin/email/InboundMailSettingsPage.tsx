/**
 * @input Nothing; reads the shared mailbox settings.
 * @output "Gelen posta ayarları": whether the reader runs, the IMAP settings form, a connection test and the switch.
 * @position `/admin/inbound-mail`, admin only (ADR-0056).
 */
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { HStack } from '@astryxdesign/core/HStack';
import { Text } from '@astryxdesign/core/Text';
import { useToast } from '@astryxdesign/core/Toast';
import { VStack } from '@astryxdesign/core/VStack';
import { zodResolver } from '@hookform/resolvers/zod';
import { useState } from 'react';
import { useForm, type Path } from 'react-hook-form';
import { useTranslation } from 'react-i18next';
import { z } from 'zod';

import { applyServerErrors, describeError, isHandledByFields, translateErrorCode } from '../../../shared/api/errorMessage';
import { ERROR_CODES } from '../../../shared/api/errors';
import { ConfirmDialog } from '../../../shared/feedback/ConfirmDialog';
import { FormAlert } from '../../../shared/feedback/FormAlert';
import { ErrorState, LoadingState } from '../../../shared/feedback/States';
import { UnsavedChangesGuard } from '../../../shared/feedback/UnsavedChangesGuard';
import { FormNumberInput, FormRadioList, FormTextInput } from '../../../shared/form/formFields';
import { formatDateTime } from '../../../shared/lib/format';
import { PageHeader } from '../../../shared/navigation/PageHeader';
import { ROUTE_META } from '../../../shared/navigation/routeMeta';
import { SectionCard } from '../../../shared/page/SectionCard';
import { USER_EMAIL_MAX_LENGTH } from '../users/userSchema';

import {
  useDisableInboundMail,
  useEnableInboundMail,
  useInboundMailSettings,
  useSaveInboundMailSettings,
  useTestInboundMailSettings,
  type InboundMailSettings,
} from './inboundSettingsApi';
import type { EmailSecurity } from './sendingApi';

/** Mirror backend `InboundMailSettings` limits. */
const HOST_MAX_LENGTH = 253;
const PASSWORD_MAX_LENGTH = 512;
const FOLDER_MAX_LENGTH = 200;
const MIN_PORT = 1;
const MAX_PORT = 65535;
const DEFAULT_FOLDER = 'INBOX';

/** IMAP without TLS would send the password in clear text, so the form does not offer it. */
const SECURITIES = ['ssl_tls', 'start_tls'] as const satisfies readonly EmailSecurity[];
const SECURITY_PORTS = { ssl_tls: 993, start_tls: 143 } as const satisfies Record<(typeof SECURITIES)[number], number>;
const isSecurity = (value: string): value is (typeof SECURITIES)[number] => (SECURITIES as readonly string[]).includes(value);

const SERVER_FIELDS = ['host', 'port', 'userName', 'password', 'folder'] as const satisfies readonly Path<FormValues>[];

const schema = z.object({
  host: z.string().trim().min(1, ERROR_CODES.required).max(HOST_MAX_LENGTH, ERROR_CODES.tooLong),
  port: z.number({ error: ERROR_CODES.required }).int(ERROR_CODES.valueInvalid).min(MIN_PORT, ERROR_CODES.valueInvalid).max(MAX_PORT, ERROR_CODES.valueInvalid),
  security: z.enum(SECURITIES),
  userName: z.string().trim().min(1, ERROR_CODES.required).max(USER_EMAIL_MAX_LENGTH, ERROR_CODES.tooLong),
  password: z.string().max(PASSWORD_MAX_LENGTH, ERROR_CODES.tooLong),
  folder: z.string().trim().max(FOLDER_MAX_LENGTH, ERROR_CODES.tooLong),
});
type FormValues = z.infer<typeof schema>;

/** The password field always starts empty: the API never returns the stored password. */
const valuesOf = (settings: InboundMailSettings): FormValues => ({
  host: settings.host,
  port: settings.port,
  security: isSecurity(settings.security) ? settings.security : 'ssl_tls',
  userName: settings.userName,
  password: '',
  folder: settings.folder,
});

function lastTestText(settings: InboundMailSettings, t: ReturnType<typeof useTranslation<'admin'>>['t']): string | null {
  if (settings.lastTestedAt === null || settings.lastTestSucceeded === null) {
    return null;
  }
  const date = formatDateTime(settings.lastTestedAt);
  return settings.lastTestSucceeded ? t('inboundMailSettings.lastTestOk', { date }) : t('inboundMailSettings.lastTestFailed', { date });
}

function ReaderStatus({ settings }: { settings: InboundMailSettings }) {
  const { t } = useTranslation('admin');
  const { t: tc } = useTranslation();
  const enable = useEnableInboundMail();
  const disable = useDisableInboundMail();
  const [confirming, setConfirming] = useState(false);
  const lastTest = lastTestText(settings, t);
  return (
    <SectionCard title={t('inboundMailSettings.statusTitle')}>
      <VStack gap={3}>
        <Text type="label">{settings.isEnabled ? t('inboundMailSettings.enabled') : t('inboundMailSettings.disabled')}</Text>
        {lastTest !== null && <Text type="supporting">{lastTest}</Text>}
        {enable.error && <Banner status="error" title={describeError(enable.error)} />}
        <HStack>
          {settings.isEnabled ? (
            <Button label={t('inboundMailSettings.disable')} variant="secondary" onClick={() => setConfirming(true)} />
          ) : (
            <Button
              label={t('inboundMailSettings.enable')}
              variant="primary"
              isDisabled={!settings.isTested}
              isLoading={enable.isPending}
              onClick={() => enable.mutate({ version: settings.version })}
            />
          )}
        </HStack>
        {!settings.isEnabled && !settings.isTested && <Text type="supporting">{t('inboundMailSettings.enableNeedsTest')}</Text>}
      </VStack>
      {confirming && (
        <ConfirmDialog
          title={t('inboundMailSettings.disable')}
          message={t('inboundMailSettings.disableConfirm')}
          confirmLabel={tc('actions.confirm')}
          variant="primary"
          isPending={disable.isPending}
          error={disable.error}
          onConfirm={() => disable.mutate({ version: settings.version }, { onSuccess: () => setConfirming(false) })}
          onCancel={() => setConfirming(false)}
        />
      )}
    </SectionCard>
  );
}

function SettingsForm({ settings }: { settings: InboundMailSettings }) {
  const { t } = useTranslation('admin');
  const showToast = useToast();
  const save = useSaveInboundMailSettings();
  const test = useTestInboundMailSettings();
  // After a conflict the fields the user did not touch follow the server, so a retry reverts nothing unseen.
  const { control, handleSubmit, reset, setError, setValue, formState } = useForm<FormValues>({
    resolver: zodResolver(schema),
    values: valuesOf(settings),
    resetOptions: { keepDirtyValues: true },
  });
  const isDirty = formState.isDirty;

  const onSecurityChange = (next: string) => {
    if (isSecurity(next)) {
      setValue('port', SECURITY_PORTS[next], { shouldDirty: true, shouldValidate: true });
    }
  };
  // A result describes the stored values, so an edit makes it stale.
  const clearStaleResult = () => {
    if (test.data !== undefined || test.error !== null) {
      test.reset();
    }
  };

  const onSubmit = handleSubmit((values) => {
    save.mutate(
      {
        host: values.host,
        port: values.port,
        security: values.security,
        userName: values.userName,
        password: values.password === '' ? null : values.password,
        folder: values.folder === '' ? null : values.folder,
        version: settings.version,
      },
      {
        onSuccess: (saved) => {
          test.reset();
          // A manual reset also takes resetOptions; without this override the typed password stays and blocks the test.
          reset(valuesOf(saved), { keepDirtyValues: false });
          showToast({ body: t('inboundMailSettings.saved') });
        },
        onError: (error) => applyServerErrors(error, setError, SERVER_FIELDS),
      },
    );
  });

  const saveMessage = save.error && !isHandledByFields(save.error, SERVER_FIELDS) ? describeError(save.error) : null;

  return (
    <SectionCard title={t('inboundMailSettings.settingsTitle')}>
      <UnsavedChangesGuard when={isDirty} />
      <form noValidate onChange={clearStaleResult} onSubmit={(event) => void onSubmit(event)}>
        <VStack gap={3}>
          <FormAlert message={saveMessage} />
          <FormTextInput control={control} name="host" label={t('inboundMailSettings.fields.host')} autoComplete="off" isRequired />
          <FormRadioList
            control={control}
            name="security"
            label={t('inboundMailSettings.fields.security')}
            options={SECURITIES.map((value) => ({ value, label: t(`inboundMailSettings.securities.${value}`) }))}
            onValueChange={onSecurityChange}
          />
          <FormNumberInput control={control} name="port" label={t('inboundMailSettings.fields.port')} min={MIN_PORT} max={MAX_PORT} isIntegerOnly />
          <FormTextInput control={control} name="userName" label={t('inboundMailSettings.fields.userName')} autoComplete="off" isRequired />
          <FormTextInput
            control={control}
            name="password"
            label={t('inboundMailSettings.fields.password')}
            type="password"
            autoComplete="new-password"
            placeholder={settings.hasPassword ? t('inboundMailSettings.passwordStored') : undefined}
            description={t('inboundMailSettings.passwordHint')}
          />
          <FormTextInput control={control} name="folder" label={t('inboundMailSettings.fields.folder')} autoComplete="off" placeholder={DEFAULT_FOLDER} />
          {test.data &&
            (test.data.ok ? (
              <Banner status="success" title={t('inboundMailSettings.testOk')} />
            ) : (
              <Banner
                status="error"
                title={translateErrorCode(test.data.errorCode ?? ERROR_CODES.unexpected)}
                description={test.data.detail === null ? undefined : t('inboundMailSettings.testDetail', { detail: test.data.detail })}
              />
            ))}
          {test.error && <Banner status="error" title={describeError(test.error)} />}
          <HStack gap={2} wrap="wrap">
            <Button type="submit" label={t('inboundMailSettings.save')} variant="primary" isLoading={save.isPending} />
            <Button
              label={t('inboundMailSettings.test')}
              variant="secondary"
              isDisabled={isDirty || !settings.hasPassword}
              isLoading={test.isPending}
              onClick={() => test.mutate()}
            />
          </HStack>
          {isDirty && <Text type="supporting">{t('inboundMailSettings.testNeedsSave')}</Text>}
        </VStack>
      </form>
    </SectionCard>
  );
}

/** The admin page that sets, tests and switches the reader of the shared mailbox. */
export function InboundMailSettingsPage() {
  const { t } = useTranslation('admin');
  const settings = useInboundMailSettings();
  return (
    <VStack gap={4}>
      <PageHeader icon={ROUTE_META.adminInboundMail.icon} description={t('inboundMailSettings.intro')} />
      {settings.isPending && <LoadingState />}
      {settings.isError && <ErrorState error={settings.error} onRetry={() => void settings.refetch()} />}
      {settings.data && (
        <>
          <ReaderStatus settings={settings.data} />
          <SettingsForm settings={settings.data} />
        </>
      )}
    </VStack>
  );
}
