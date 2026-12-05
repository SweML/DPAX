import http from 'k6/http';
import execution from 'k6/execution';
import { check } from 'k6';
import { Counter, Trend } from 'k6/metrics';

const cases = JSON.parse(__ENV.DPAX_LOAD_CASES);
const seconds = Number(__ENV.DPAX_LOAD_SECONDS);
const warmup = Number(__ENV.DPAX_LOAD_WARMUP_SECONDS);
const users = Number(__ENV.DPAX_LOAD_USERS);
const metrics = cases.map(test => ({
    duration: new Trend(`search_${test.name}_ms`, true),
    requests: new Counter(`search_${test.name}_requests`),
    failures: new Counter(`search_${test.name}_failures`),
}));
const thresholds = {
    'http_req_failed{scenario:measurement}': ['rate==0'],
    'checks{scenario:measurement}': ['rate==1'],
};
for (const test of cases) {
    thresholds[`search_${test.name}_requests`] = ['count>0'];
}

export const options = {
    scenarios: {
        warmup: { executor: 'constant-vus', vus: users, duration: `${warmup}s`, exec: 'search', gracefulStop: '0s' },
        measurement: { executor: 'constant-vus', vus: users, duration: `${seconds}s`, startTime: `${warmup}s`, exec: 'search', gracefulStop: '30s' },
    },
    thresholds,
    summaryTrendStats: ['avg', 'med', 'p(95)', 'p(99)', 'max'],
};

export function search() {
    const index = execution.vu.iterationInScenario % cases.length;
    const test = cases[index];
    const response = http.get(`${__ENV.DPAX_LOAD_BASE_URL}/v3/search${test.parameters}`, {
        redirects: 0, timeout: '30s', tags: { name: test.name },
    });
    let result;
    try { result = response.json(); } catch { result = null; }
    const valid = check(response, {
        'valid search response': r => r.status === 200 && result !== null
            && result.totalHits === test.totalHits && Array.isArray(result.data) && result.data.length === test.pageSize,
    });
    if (execution.scenario.name === 'measurement') {
        metrics[index].duration.add(response.timings.duration);
        metrics[index].requests.add(1);
        metrics[index].failures.add(valid ? 0 : 1);
    }
}

export function handleSummary(data) {
    const elapsed = Math.max(seconds, data.state.testRunDurationMs / 1000 - warmup);
    const rows = cases.map(test => {
        const values = data.metrics[`search_${test.name}_ms`]?.values ?? {};
        const count = data.metrics[`search_${test.name}_requests`]?.values.count ?? 0;
        const failures = data.metrics[`search_${test.name}_failures`]?.values.count ?? 0;
        return [test.name, count, failures, count / elapsed, values.avg ?? 0, values.med ?? 0,
            values['p(95)'] ?? 0, values['p(99)'] ?? 0, values.max ?? 0];
    });
    const headers = ['query', 'requests', 'failures', 'rps', 'mean_ms', 'p50_ms', 'p95_ms', 'p99_ms', 'max_ms'];
    const formatted = rows.map(row => row.map(value => typeof value === 'number' ? value.toFixed(2) : value));
    const markdown = `# Search load results\n\n| ${headers.join(' | ')} |\n| ${headers.map(() => '---').join(' | ')} |\n`
        + formatted.map(row => `| ${row.join(' | ')} |`).join('\n') + '\n';
    return {
        stdout: '\n' + markdown,
        'summary.json': JSON.stringify(data, null, 2),
        'summary.csv': [headers, ...rows].map(row => row.join(',')).join('\n') + '\n',
        'summary.md': markdown,
        'summary.html': '<!doctype html><meta charset="utf-8"><title>Search load results</title>'
            + '<style>body{font:16px system-ui;margin:2rem}th,td{padding:.5rem;text-align:right}th:first-child,td:first-child{text-align:left}</style>'
            + '<h1>Search load results</h1><table><thead><tr>' + headers.map(value => `<th>${value}</th>`).join('')
            + '</tr></thead><tbody>' + formatted.map(row => '<tr>' + row.map(value => `<td>${value}</td>`).join('') + '</tr>').join('')
            + '</tbody></table>',
    };
}
