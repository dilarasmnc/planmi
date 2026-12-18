import { useTranslation } from 'react-i18next'

/** Sıra numarası (1'den) + yukarı/aşağı ok düğmeleri; sıralama mantığı `useReorder`'da. */
export function OrderControls({ index, count, name, canEdit, disabled, onMove }: {
  index: number; count: number; name: string; canEdit: boolean; disabled?: boolean; onMove: (dir: -1 | 1) => void
}) {
  const { t } = useTranslation()
  return (
    <span className="order-ctl" data-order={index + 1}>
      <span className="order-no" aria-label={t('order.position', { n: index + 1 })}>{index + 1}</span>
      {canEdit && (
        <>
          <button type="button" className="order-btn" disabled={disabled || index === 0}
            aria-label={t('order.up', { name })} title={t('order.upShort')} onClick={() => onMove(-1)}>
            <svg viewBox="0 0 16 16" width="14" height="14" aria-hidden="true"><path fill="currentColor" d="M8 3.5 13 9h-3.2v3.5H6.2V9H3z" /></svg>
          </button>
          <button type="button" className="order-btn" disabled={disabled || index === count - 1}
            aria-label={t('order.down', { name })} title={t('order.downShort')} onClick={() => onMove(1)}>
            <svg viewBox="0 0 16 16" width="14" height="14" aria-hidden="true"><path fill="currentColor" d="M8 12.5 3 7h3.2V3.5h3.6V7H13z" /></svg>
          </button>
        </>
      )}
    </span>
  )
}
