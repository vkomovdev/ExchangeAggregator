const API_BASE = ''

export async function fetchExchanges() {
  const res = await fetch(`${API_BASE}/api/exchanges`)
  if (!res.ok) throw new Error(`GET /api/exchanges -> ${res.status}`)
  return res.json()
}

export async function fetchMetrics() {
  const res = await fetch(`${API_BASE}/api/metrics`)
  if (!res.ok) throw new Error(`GET /api/metrics -> ${res.status}`)
  return res.json()
}

export async function fetchRecentTicks(limit = 500) {
  const res = await fetch(`${API_BASE}/api/ticks/recent?limit=${limit}`)
  if (!res.ok) throw new Error(`GET /api/ticks/recent -> ${res.status}`)
  return res.json()
}

export async function sendControlCommand(exchange, command, params = {}) {
  const query = new URLSearchParams(params).toString()
  const url = `${API_BASE}/api/control/${exchange}/${command}${query ? `?${query}` : ''}`
  const res = await fetch(url, { method: 'POST' })
  if (!res.ok) {
    const body = await res.json().catch(() => ({}))
    throw new Error(body.error || `POST ${url} -> ${res.status}`)
  }
  return res.json()
}

/**
 * Открывает WebSocket до /ws/live и вызывает onTick для каждого полученного тика.
 * Переподключается сам при обрыве, с простым фиксированным интервалом - это
 * дашборд для наблюдения, а не часть системы, устойчивость которой мы проверяем.
 */
export function connectLiveTicks(onTick, onStatusChange) {
  let socket = null
  let stopped = false

  function connect() {
    if (stopped) return
    const proto = window.location.protocol === 'https:' ? 'wss' : 'ws'
    socket = new WebSocket(`${proto}://${window.location.host}/ws/live`)

    socket.onopen = () => onStatusChange?.('connected')
    socket.onclose = () => {
      onStatusChange?.('disconnected')
      if (!stopped) setTimeout(connect, 1500)
    }
    socket.onerror = () => socket.close()
    socket.onmessage = (event) => {
      try {
        onTick(JSON.parse(event.data))
      } catch {
        // игнорируем неразборчивое сообщение
      }
    }
  }

  connect()

  return () => {
    stopped = true
    socket?.close()
  }
}
