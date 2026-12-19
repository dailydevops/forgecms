// Warm-request load scenario against the ForgeCMS sample (WP-222). Run it with the explicit-start k6 resource of the
// AppHost or with a local k6: k6 run -e BASE_URL=http://localhost:5080 benchmarks/k6/sample.js
// The thresholds document the target (p95 under 5 ms for warm requests, NFR-13); they do not stop the run.
import http from 'k6/http';
import { check } from 'k6';

const base = __ENV.BASE_URL || 'http://localhost:5080';

export const options = {
  scenarios: {
    warm: {
      executor: 'ramping-vus',
      startVUs: 1,
      stages: [
        { duration: '10s', target: 10 },
        { duration: '10s', target: 50 },
        { duration: '10s', target: 100 },
        { duration: '5s', target: 0 },
      ],
    },
  },
  thresholds: {
    // abortOnFail is false by default: a missed threshold is reported, the run goes on.
    http_req_failed: ['rate<0.01'],
    http_req_duration: ['p(95)<5'],
  },
};

const pages = ['/', '/posts/hello-forgecms', '/posts/', '/sitemap.xml'];

// Requests every address once so the page cache is warm before the measured stages.
export function setup() {
  for (const page of pages) {
    const response = http.get(`${base}${page}`);
    if (response.status !== 200) {
      throw new Error(`${page} answered ${response.status}; check BASE_URL and the sample.`);
    }
  }
}

export default function () {
  for (const page of pages) {
    const response = http.get(`${base}${page}`, { tags: { page } });
    check(response, { 'status is 200': (r) => r.status === 200 });
  }
}
