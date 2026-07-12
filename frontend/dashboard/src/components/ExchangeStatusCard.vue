<script setup>
import { computed } from 'vue'

const props = defineProps({
  status: { type: Object, required: true },
})

const stateClass = computed(() => {
  switch (props.status.state) {
    case 'Connected': return 'ok'
    case 'Connecting': return 'warn'
    case 'Reconnecting': return 'warn'
    default: return 'bad'
  }
})

const stateLabel = computed(() => ({
  Connected: 'подключено',
  Connecting: 'подключение…',
  Reconnecting: 'переподключение…',
  Stopped: 'остановлено',
}[props.status.state] ?? props.status.state))

function ageSeconds(iso) {
  if (!iso) return null
  return Math.max(0, Math.round((Date.now() - new Date(iso).getTime()) / 1000))
}

const lastMessageAge = computed(() => ageSeconds(props.status.lastMessageAt))
</script>

<template>
  <div class="card status-card">
    <div class="status-card__header">
      <span class="dot" :class="stateClass"></span>
      <h3>{{ status.name }}</h3>
    </div>
    <div class="status-card__state" :class="stateClass">{{ stateLabel }}</div>
    <dl class="status-card__stats">
      <dt>последнее сообщение</dt>
      <dd>{{ lastMessageAge !== null ? `${lastMessageAge}с назад` : '-' }}</dd>
      <dt>переподключений</dt>
      <dd>{{ status.reconnectCount }}</dd>
      <dt v-if="status.lastError">последняя ошибка</dt>
      <dd v-if="status.lastError" class="status-card__error" :title="status.lastError">{{ status.lastError }}</dd>
    </dl>
  </div>
</template>

<style scoped>
.status-card__header {
  display: flex;
  align-items: center;
  gap: 8px;
}
.status-card__header h3 {
  margin: 0;
  font-size: 1.05rem;
}
.dot {
  width: 10px;
  height: 10px;
  border-radius: 50%;
  flex-shrink: 0;
}
.dot.ok { background: var(--color-ok); box-shadow: 0 0 6px var(--color-ok); }
.dot.warn { background: var(--color-warn); box-shadow: 0 0 6px var(--color-warn); }
.dot.bad { background: var(--color-bad); box-shadow: 0 0 6px var(--color-bad); }

.status-card__state {
  margin-top: 6px;
  font-size: 0.85rem;
  font-weight: 600;
  text-transform: uppercase;
  letter-spacing: 0.04em;
}
.status-card__state.ok { color: var(--color-ok); }
.status-card__state.warn { color: var(--color-warn); }
.status-card__state.bad { color: var(--color-bad); }

.status-card__stats {
  margin: 10px 0 0;
  display: grid;
  grid-template-columns: auto 1fr;
  gap: 2px 10px;
  font-size: 0.8rem;
}
.status-card__stats dt {
  color: var(--text-dim);
}
.status-card__stats dd {
  margin: 0;
  text-align: right;
  font-variant-numeric: tabular-nums;
}
.status-card__error {
  color: var(--color-bad);
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  max-width: 220px;
}
</style>
