<script setup>
import { onBeforeUnmount, onMounted, reactive, ref } from 'vue'
import ExchangeStatusCard from './components/ExchangeStatusCard.vue'
import MetricsPanel from './components/MetricsPanel.vue'
import TickerChart from './components/TickerChart.vue'
import ControlPanel from './components/ControlPanel.vue'
import { fetchExchanges, fetchMetrics, fetchRecentTicks, connectLiveTicks } from './api.js'

const MAX_POINTS = 60
const POLL_INTERVAL_MS = 2000

const exchanges = ref([])
const metrics = ref(null)
const liveStatus = ref('connecting')
const tickerOrder = ref([]) // сохраняем порядок появления тикеров, чтобы плитки не прыгали
const series = reactive({}) // ticker -> [{ time, price, source }]

let pollTimer = null
let disconnectLive = null

function pushPoint(tick) {
  const ticker = tick.ticker
  if (!series[ticker]) {
    series[ticker] = []
    tickerOrder.value.push(ticker)
  }
  const arr = series[ticker]
  arr.push({ time: new Date(tick.timestamp), price: tick.price, source: tick.source })
  if (arr.length > MAX_POINTS) arr.splice(0, arr.length - MAX_POINTS)
}

async function poll() {
  try {
    const [ex, m] = await Promise.all([fetchExchanges(), fetchMetrics()])
    exchanges.value = ex
    metrics.value = m
  } catch (e) {
    console.error('poll failed', e)
  }
}

async function loadInitialHistory() {
  try {
    const recent = await fetchRecentTicks(500)
    for (const tick of recent) pushPoint(tick)
  } catch (e) {
    console.error('failed to load initial history', e)
  }
}

onMounted(async () => {
  await loadInitialHistory()
  await poll()
  pollTimer = setInterval(poll, POLL_INTERVAL_MS)
  disconnectLive = connectLiveTicks(pushPoint, (status) => { liveStatus.value = status })
})

onBeforeUnmount(() => {
  clearInterval(pollTimer)
  disconnectLive?.()
})
</script>

<template>
  <div class="dashboard">
    <header class="dashboard__header">
      <h1>Exchange Aggregator - дашборд</h1>
      <span class="live-badge" :class="liveStatus">
        <span class="dot"></span>
        live-поток: {{ liveStatus === 'connected' ? 'подключен' : 'переподключение…' }}
      </span>
    </header>

    <section class="dashboard__row">
      <ExchangeStatusCard v-for="ex in exchanges" :key="ex.name" :status="ex" />
      <MetricsPanel :metrics="metrics" class="metrics-panel--wide" />
    </section>

    <section class="dashboard__row">
      <TickerChart
        v-for="ticker in tickerOrder"
        :key="ticker"
        :ticker="ticker"
        :points="series[ticker]"
      />
    </section>

    <section class="dashboard__row">
      <ControlPanel :exchanges="exchanges.map((e) => e.name)" />
    </section>
  </div>
</template>

<style scoped>
.dashboard {
  max-width: 1200px;
  margin: 0 auto;
  padding: 24px 20px 60px;
}
.dashboard__header {
  display: flex;
  justify-content: space-between;
  align-items: center;
  margin-bottom: 20px;
}
.dashboard__header h1 {
  font-size: 1.4rem;
  margin: 0;
}
.dashboard__row {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(220px, 1fr));
  gap: 16px;
  margin-bottom: 20px;
}
.metrics-panel--wide {
  grid-column: span 2;
}

.live-badge {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  font-size: 0.8rem;
  color: var(--text-dim);
}
.live-badge .dot {
  width: 8px;
  height: 8px;
  border-radius: 50%;
  background: var(--color-bad);
}
.live-badge.connected .dot {
  background: var(--color-ok);
  box-shadow: 0 0 6px var(--color-ok);
}
</style>
