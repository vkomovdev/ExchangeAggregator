<script setup>
import { onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { Chart, LineController, LineElement, PointElement, LinearScale, CategoryScale, Tooltip, Filler } from 'chart.js'

Chart.register(LineController, LineElement, PointElement, LinearScale, CategoryScale, Tooltip, Filler)

const props = defineProps({
  ticker: { type: String, required: true },
  points: { type: Array, required: true }, // [{ time: Date, price: Number, source: String }]
})

const canvasEl = ref(null)
let chart = null

function formatTime(d) {
  return d.toLocaleTimeString('ru-RU', { hour12: false })
}

function buildDataset() {
  return {
    labels: props.points.map((p) => formatTime(p.time)),
    datasets: [
      {
        data: props.points.map((p) => p.price),
        borderColor: '#4dabf7',
        backgroundColor: 'rgba(77,171,247,0.12)',
        fill: true,
        borderWidth: 1.5,
        pointRadius: 0,
        tension: 0.15,
      },
    ],
  }
}

onMounted(() => {
  chart = new Chart(canvasEl.value, {
    type: 'line',
    data: buildDataset(),
    options: {
      responsive: true,
      maintainAspectRatio: false,
      animation: false,
      plugins: {
        legend: { display: false },
        tooltip: {
          callbacks: {
            afterLabel: (ctx) => props.points[ctx.dataIndex]?.source ?? '',
          },
        },
      },
      scales: {
        x: { display: false },
        y: {
          ticks: { color: '#9aa4b2', font: { size: 10 } },
          grid: { color: 'rgba(255,255,255,0.06)' },
        },
      },
    },
  })
})

watch(
  () => props.points,
  () => {
    if (!chart) return
    const next = buildDataset()
    chart.data.labels = next.labels
    chart.data.datasets[0].data = next.datasets[0].data
    chart.update('none')
  },
  { deep: false }
)

onBeforeUnmount(() => chart?.destroy())

const lastPoint = ref(null)
watch(
  () => props.points,
  (pts) => { lastPoint.value = pts.length ? pts[pts.length - 1] : null },
  { immediate: true }
)
</script>

<template>
  <div class="card chart-card">
    <div class="chart-card__header">
      <h3>{{ ticker }}</h3>
      <span v-if="lastPoint" class="chart-card__price">{{ lastPoint.price.toFixed(2) }}</span>
    </div>
    <div class="chart-card__canvas">
      <canvas ref="canvasEl"></canvas>
    </div>
  </div>
</template>

<style scoped>
.chart-card__header {
  display: flex;
  justify-content: space-between;
  align-items: baseline;
}
.chart-card__header h3 {
  margin: 0;
  font-size: 1rem;
}
.chart-card__price {
  font-variant-numeric: tabular-nums;
  font-weight: 700;
  color: var(--accent);
}
.chart-card__canvas {
  height: 140px;
  margin-top: 8px;
}
</style>
