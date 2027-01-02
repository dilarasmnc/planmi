/**
 * Denetim kaydı işlem kodlarının okunur adları [TR, EN]. Yalnızca süper admin sayfasında kullanıldığı için ana paketteki dil
 * dosyalarında değil burada tutulur. Backend'e yeni işlem kodu eklenince buraya da eklenir (Vitest: auditActions.test.ts).
 */
const ACTIONS: Record<string, readonly [tr: string, en: string]> = {
  'admin.clinic.activate': ['Klinik aktifleştirildi', 'Clinic activated'],
  'admin.clinic.create': ['Klinik oluşturuldu', 'Clinic created'],
  'admin.clinic.suspend': ['Klinik askıya alındı', 'Clinic suspended'],
  'admin.clinic.update': ['Klinik bilgileri güncellendi', 'Clinic details updated'],
  'admin.kvkkJob.dryRun': ['KVKK gece işi: kuru çalıştırma', 'Data protection job: dry run'],
  'admin.kvkkJob.run': ['KVKK gece işi elle çalıştırıldı', 'Data protection job run manually'],
  'admin.user.activate': ['Kullanıcı aktifleştirildi', 'User activated'],
  'admin.user.changeRole': ['Kullanıcı rolü değiştirildi', 'User role changed'],
  'admin.user.create': ['Kullanıcı oluşturuldu', 'User created'],
  'admin.user.deactivate': ['Kullanıcı pasifleştirildi', 'User deactivated'],
  'admin.user.passwordReset': ['Kullanıcıya şifre sıfırlama gönderildi', 'Password reset sent to user'],
  'admin.viewSession.blocked': ['Görüntüleme oturumu: engellenen istek', 'View session: blocked request'],
  'admin.viewSession.read': ['Görüntüleme oturumu: veri okundu', 'View session: data read'],
  'admin.viewSession.startEdit': ['Görüntüleme oturumu açıldı (düzenleme)', 'View session started (edit mode)'],
  'admin.viewSession.startReadOnly': ['Görüntüleme oturumu açıldı (salt okunur)', 'View session started (read-only)'],
  'admin.viewSession.write': ['Görüntüleme oturumu: veri değiştirildi', 'View session: data changed'],
  'ai.contentDraft.apply': ['AI taslağı forma aktarıldı', 'AI draft applied to the form'],
  'ai.contentDraft.create': ['AI taslağı üretildi', 'AI draft generated'],
  'ai.contentDraft.discard': ['AI taslağından vazgeçildi', 'AI draft discarded'],
  'ai.treatmentSuggestion': ['AI tedavi önerisi istendi', 'AI treatment suggestion requested'],
  'appointment.backdated': ['Geçmiş saate randevu kaydedildi', 'Appointment saved in the past'],
  'appointment.create': ['Randevu oluşturuldu', 'Appointment created'],
  'appointment.note.add': ['Randevuya not eklendi', 'Appointment note added'],
  'appointment.online.cancel': ['Hasta randevusunu iptal etti', 'Patient cancelled the appointment'],
  'appointment.online.create': ['Hasta online randevu aldı', 'Patient booked online'],
  'appointment.online.reschedule': ['Hasta randevusunu taşıdı', 'Patient rescheduled the appointment'],
  'appointment.outsideWorkingHoursOverride': ['Mesai dışı randevu onaylandı', 'Outside-hours appointment confirmed'],
  'appointment.reschedule': ['Randevu taşındı', 'Appointment rescheduled'],
  'appointment.status': ['Randevu durumu değiştirildi', 'Appointment status changed'],
  'appointment.update': ['Randevu güncellendi', 'Appointment updated'],
  'auth.login': ['Giriş yapıldı', 'Logged in'],
  'auth.logoutAll': ['Tüm cihazlardan çıkış yapıldı', 'Signed out on all devices'],
  'auth.refreshRetry': ['Oturum yenileme tekrarlandı (bağlantı kesintisi)', 'Session refresh repeated (connection loss)'],
  'auth.refreshReuse': ['Eski oturum anahtarı kullanıldı, tüm oturumlar kapatıldı', 'Old session key reused, all sessions closed'],
  'auth.passwordChanged': ['Şifre değiştirildi', 'Password changed'],
  'auth.passwordReset': ['Şifre bağlantıyla belirlendi', 'Password set via link'],
  'clinic.settings.update': ['Klinik ayarları güncellendi', 'Clinic settings updated'],
  'clinic.staff.create': ['Personel eklendi', 'Staff member added'],
  'clinic.staff.passwordReset': ['Personele şifre sıfırlama gönderildi', 'Password reset sent to staff member'],
  'clinic.staff.revokeSessions': ['Personelin oturumları kapatıldı', 'Staff member signed out everywhere'],
  'clinic.staff.update': ['Personel güncellendi', 'Staff member updated'],
  'consentText.publish': ['KVKK metni yayınlandı', 'Privacy text published'],
  'consentText.templateUpgrade': ['KVKK metni yeni şablona yükseltildi', 'Privacy text upgraded to the new template'],
  'consentText.templateUpgradeNoticeDismissed': ['KVKK şablon uyarısı kapatıldı', 'Privacy template notice dismissed'],
  'dataRequest.approve': ['Veri silme talebi onaylandı', 'Data deletion request approved'],
  'dataRequest.create': ['Veri silme talebi alındı', 'Data deletion request received'],
  'dataRequest.reject': ['Veri silme talebi reddedildi', 'Data deletion request declined'],
  'demo.seed': ['Demo verisi kuruldu', 'Demo data created'],
  'page.publish': ['Tanıtım sayfası yayınlandı', 'Clinic page published'],
  'page.unpublish': ['Tanıtım sayfası yayından kaldırıldı', 'Clinic page unpublished'],
  'patient.anonymize': ['Hasta anonimleştirildi', 'Patient anonymised'],
  'patient.checkupReminder.optOut': ['Hasta kontrol hatırlatmasından vazgeçti', 'Patient opted out of check-up reminders'],
  'patient.online.update': ['Hasta bilgisi online randevuyla güncellendi', 'Patient details updated by online booking'],
  'series.cancel': ['Tedavi serisi iptal edildi', 'Treatment series cancelled'],
  'series.create': ['Tedavi serisi oluşturuldu', 'Treatment series created'],
  'series.replan': ['Seri seansı yeniden planlandı', 'Series session replanned'],
  'survey.respond': ['Hasta anketi yanıtladı', 'Patient answered the survey'],
}

export const AUDIT_ACTION_CODES = Object.keys(ACTIONS)

/** Bilinmeyen kod (ör. eski sürümden veya henüz çevrilmemiş) olduğu gibi gösterilir; kayıt hiçbir zaman boş görünmez. */
export function auditActionLabel(code: string, lang: string): string {
  if (!Object.hasOwn(ACTIONS, code)) return code
  return ACTIONS[code][lang.startsWith('en') ? 1 : 0]
}
