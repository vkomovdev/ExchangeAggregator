<script setup>
import { computed } from 'vue'

const props = defineProps({
  metrics: { type: Object, default: null },
})

function pct(fill, capacity) {
  if (!capacity) return 0
  return Math.min(100, Math.round((fill / capacity) * 100))
}

const ingestPct = computed(() => pct(props.metrics?.ingestQueueFill, props.metrics?.channelCapacity))
const storagePct = computed(() => pct(props.metrics?.storageQueueFill, props.metrics?.channelCapacity))
const overflowPct = computed(() => pct(props.metrics?.overflowBatches, props.metrics?.overflowCapacity))
</script>

<template>
  <div class="card metrics-panel">
    <h3>Метрики агрегатора</h3>
    <div v-if="!metrics" class="muted">загрузка…</div>
    <template v-else>
      <div class="stat-grid">
        <div class="stat"><span class="stat__value">{{ metrics.received }}</span><span class="stat__label">получено</span></div>
        <div class="stat"><span class="stat__value">{{ metrics.unique }}</span><span class="stat__label">уникальных</span></div>
        <div class="stat"><span class="stat__value">{{ metrics.duplicates }}</span><span class="stat__label">дубликатов</span></div>
        <div class="stat" :title="'Счётчик в памяти текущего процесса, обнуляется при перезапуске агрегатора'">
          <span class="stat__value">{{ metrics.written }}</span><span class="stat__label">записано (с рестарта)</span>
        </div>
        <div class="stat" :title="'Реальное количество строк в Postgres - накапливается между перезапусками'">
          <span class="stat__value">{{ metrics.totalInDb }}</span><span class="stat__label">всего строк в БД</span>
        </div>
        <div class="stat" :class="{ danger: metrics.dbDropped > 0 }">
          <span class="stat__value">{{ metrics.dbDropped }}</span><span class="stat__label">отброшено (БД)</span>
        </div>
        <div class="stat"><span class="stat__value">{{ metrics.reconnects }}</span><span class="stat__label">переподключений</span></div>
        <div class="stat" v-if="metrics.parseFailures"><span class="stat__value">{{ metrics.parseFailures }}</span><span class="stat__label">ошибок парсинга</span></div>
      </div>
      <p class="muted metrics-panel__note">
        «Записано» - счётчик в памяти этого процесса, обнуляется при перезапуске.
        «Всего строк в БД» - реальное число строк в Postgres, переживает перезапуски.
      </p>

      <div class="bars">
        <div class="bar-row">
          <span class="bar-row__label">Ingest queue</span>
          <div class="bar"><div class="bar__fill" :style="{ width: ingestPct + '%' }"></div></div>
          <span class="bar-row__value">{{ metrics.ingestQueueFill }}/{{ metrics.channelCapacity }}</span>
        </div>
        <div class="bar-row">
          <span class="bar-row__label">Storage queue</span>
          <div class="bar"><div class="bar__fill" :style="{ width: storagePct + '%' }"></div></div>
          <span class="bar-row__value">{{ metrics.storageQueueFill }}/{{ metrics.channelCapacity }}</span>
        </div>
        <div class="bar-row">
          <span class="bar-row__label">Overflow batches</span>
          <div class="bar"><div class="bar__fill" :class="{ danger: overflowPct > 0 }" :style="{ width: overflowPct + '%' }"></div></div>
          <span class="bar-row__value">{{ metrics.overflowBatches }}/{{ metrics.overflowCapacity }}</span>
        </div>
      </div>
    </template>
  </div>
</template>

<style scoped>
.stat-grid {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(110px, 1fr));
  gap: 12px;
  margin-top: 10px;
}
.metrics-panel__note {
  margin-top: 10px;
}
.stat {
  display: flex;
  flex-direction: column;
}
.stat__value {
  font-size: 1.4rem;
  font-weight: 700;
  font-variant-numeric: tabular-nums;
}
.stat__label {
  font-size: 0.72rem;
  color: var(--text-dim);
  text-transform: uppercase;
  letter-spacing: 0.03em;
}
.stat.danger .stat__value {
  color: var(--color-bad);
}

.bars {
  margin-top: 16px;
  display: flex;
  flex-direction: column;
  gap: 8px;
}
.bar-row {
  display: grid;
  grid-template-columns: 120px 1fr 90px;
  align-items: center;
  gap: 8px;
  font-size: 0.78rem;
}
.bar-row__label { color: var(--text-dim); }
.bar-row__value { text-align: right; font-variant-numeric: tabular-nums; color: var(--text-dim); }
.bar {
  height: 8px;
  border-radius: 4px;
  background: var(--bg-inset);
  overflow: hidden;
}
.bar__fill {
  height: 100%;
  background: var(--accent);
  transition: width 0.3s ease;
}
.bar__fill.danger { background: var(--color-bad); }
</style>
