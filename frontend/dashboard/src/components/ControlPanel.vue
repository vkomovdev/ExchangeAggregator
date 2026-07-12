<script setup>
import { ref } from 'vue'
import { sendControlCommand } from '../api.js'

const props = defineProps({
  exchanges: { type: Array, required: true }, // ['Bybit','Binance','Polygon']
})

const log = ref([]) // { time, text, ok }
const busy = ref({})

function pushLog(text, ok = true) {
  log.value.unshift({ time: new Date().toLocaleTimeString('ru-RU', { hour12: false }), text, ok })
  if (log.value.length > 30) log.value.pop()
}

async function fire(exchange, command, params, label) {
  const key = `${exchange}:${command}`
  busy.value[key] = true
  try {
    await sendControlCommand(exchange, command, params)
    pushLog(`${exchange}: ${label}`, true)
  } catch (e) {
    pushLog(`${exchange}: ошибка - ${e.message}`, false)
  } finally {
    busy.value[key] = false
  }
}
</script>

<template>
  <div class="card control-panel">
    <h3>Панель управления (инъекция сбоев)</h3>
    <p class="muted">
      Команды идут через control-эндпоинт агрегатора напрямую к имитатору биржи -
      это тот же механизм, которым проверялась устойчивость системы.
    </p>
    <div class="control-panel__grid">
      <div v-for="ex in exchanges" :key="ex" class="control-panel__row">
        <span class="control-panel__exchange">{{ ex }}</span>
        <button
          :disabled="busy[`${ex}:disconnect`]"
          @click="fire(ex, 'disconnect', {}, 'разрыв соединения')"
        >Disconnect</button>
        <button
          :disabled="busy[`${ex}:duplicate`]"
          @click="fire(ex, 'duplicate', { count: 5 }, 'дубликат x5')"
        >Duplicate ×5</button>
        <button
          :disabled="busy[`${ex}:pause`]"
          @click="fire(ex, 'pause', { seconds: 15 }, 'пауза 15с (зависание)')"
        >Pause 15s</button>
      </div>
    </div>

    <div class="control-panel__log">
      <div v-for="(entry, i) in log" :key="i" class="log-entry" :class="{ bad: !entry.ok }">
        <span class="log-entry__time">{{ entry.time }}</span>
        <span>{{ entry.text }}</span>
      </div>
      <div v-if="!log.length" class="muted">команд ещё не отправлялось</div>
    </div>
  </div>
</template>

<style scoped>
.control-panel__grid {
  margin-top: 10px;
  display: flex;
  flex-direction: column;
  gap: 8px;
}
.control-panel__row {
  display: flex;
  align-items: center;
  gap: 8px;
}
.control-panel__exchange {
  width: 60px;
  font-weight: 600;
}
button {
  background: var(--bg-inset);
  color: var(--text);
  border: 1px solid var(--border);
  border-radius: 6px;
  padding: 6px 12px;
  font-size: 0.8rem;
  cursor: pointer;
}
button:hover:not(:disabled) { border-color: var(--accent); color: var(--accent); }
button:disabled { opacity: 0.5; cursor: default; }

.control-panel__log {
  margin-top: 14px;
  max-height: 160px;
  overflow-y: auto;
  font-size: 0.78rem;
  border-top: 1px solid var(--border);
  padding-top: 8px;
  display: flex;
  flex-direction: column;
  gap: 4px;
}
.log-entry { color: var(--text-dim); }
.log-entry.bad { color: var(--color-bad); }
.log-entry__time { font-variant-numeric: tabular-nums; margin-right: 8px; }
</style>
