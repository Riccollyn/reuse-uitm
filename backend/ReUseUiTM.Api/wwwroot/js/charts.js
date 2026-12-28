// Draws the sustainability charts from the figures in each canvas's data-values.
(() => {
    const colors = { Borrow: '#6a3fb5', Donate: '#2e8b3d', Exchange: '#e09a00' }
    const ink = '#1f1a33', muted = '#6b6880', grid = '#eceaf3'
    Chart.defaults.font.family = getComputedStyle(document.body).fontFamily
    Chart.defaults.font.size = 12
    Chart.defaults.color = muted
    Chart.defaults.maintainAspectRatio = false
    if (matchMedia('(prefers-reduced-motion: reduce)').matches) Chart.defaults.animation = false
    const counts = { beginAtZero: true, ticks: { precision: 0 }, grid: { color: grid }, border: { display: false } }
    const names = { grid: { display: false }, border: { color: grid }, ticks: { color: ink } }

    // Writes each bar's value just past its end.
    const barValues = {
        id: 'barValues',
        afterDatasetsDraw(chart) {
            const { ctx, data } = chart
            ctx.save()
            ctx.fillStyle = ink
            ctx.font = `600 13px ${Chart.defaults.font.family}`
            ctx.textBaseline = 'middle'
            chart.getDatasetMeta(0).data.forEach((bar, i) => ctx.fillText(data.datasets[0].data[i], bar.x + 8, bar.y))
            ctx.restore()
        }
    }

    const charts = {
        types: values => ({
            type: 'bar',
            data: {
                labels: Object.keys(colors),
                datasets: [{ label: 'Completed', data: values, backgroundColor: Object.values(colors), maxBarThickness: 24, borderRadius: 4 }]
            },
            options: { indexAxis: 'y', layout: { padding: { right: 32 } }, scales: { x: counts, y: names }, plugins: { legend: { display: false } } },
            plugins: [barValues]
        }),
        months: values => ({
            type: 'bar',
            data: {
                labels: values.labels,
                datasets: Object.entries(colors).map(([label, color]) => ({
                    label, data: values[label.toLowerCase()], backgroundColor: color, maxBarThickness: 24, borderRadius: 4,
                    borderColor: '#fff', borderWidth: { top: 2 }
                }))
            },
            options: {
                interaction: { mode: 'index', intersect: false },
                scales: { x: { ...names, stacked: true }, y: { ...counts, stacked: true } },
                plugins: { legend: { position: 'bottom', labels: { color: ink, boxWidth: 12, boxHeight: 12 } } }
            }
        })
    }
    const draw = () => {
        for (const canvas of document.querySelectorAll('canvas[data-chart]'))
            new Chart(canvas, charts[canvas.dataset.chart](JSON.parse(canvas.dataset.values)))
    }
    // Labels are measured once, so wait briefly for the web font or they can be cut off.
    const font = Promise.all(['400', '600'].map(weight => document.fonts.load(`${weight} 12px Poppins`))).catch(() => {})
    Promise.race([font, new Promise(resolve => setTimeout(resolve, 1500))]).then(draw)
})()
