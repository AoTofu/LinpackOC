// linpack-engine: runs one LINPACK solve plus a per-core consistency check and
// reports JSON lines on stdout.  Runs as a child process so that a crash caused
// by an unstable overclock is reported by the GUI instead of taking it down.
//
//   linpack-engine --n 20000 --core-n 4000
#define WIN32_LEAN_AND_MEAN
#define _WIN32_WINNT 0x0A00
#include <windows.h>
#include <tlhelp32.h>
#include <mmsystem.h>
#include <intrin.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <stdint.h>
#include <math.h>
#include <float.h>

typedef void (*dgetrf_t)(const int*, const int*, double*, const int*, int*, int*);
typedef void (*dgetrs_t)(const char*, const int*, const int*, const double*, const int*, const int*, double*, const int*, int*);
typedef void (*setnt_t)(int);
typedef char *(*str_t)(void);

static dgetrf_t p_getrf;
static dgetrs_t p_getrs;
static setnt_t p_setnt;
static int g_cores, g_lp[64];
static DWORD_PTR g_mask, g_all;

static double now(void) {
    static LARGE_INTEGER f; LARGE_INTEGER t;
    if (!f.QuadPart) QueryPerformanceFrequency(&f);
    QueryPerformanceCounter(&t);
    return (double)t.QuadPart / (double)f.QuadPart;
}
static void emit(void) { if (fflush(stdout)) ExitProcess(3); }   // GUI is gone
static double finite_or(double v) { return isfinite(v) ? v : 1e99; }

// ---- matrix: element (i,j) is a pure function, so it can be regenerated for the residual
static inline uint64_t mix(uint64_t z) {
    z = (z ^ (z >> 30)) * 0xbf58476d1ce4e5b9ULL;
    z = (z ^ (z >> 27)) * 0x94d049bb133111ebULL;
    return z ^ (z >> 31);
}
static inline double elem(uint64_t base, int i) {
    return (double)(int64_t)mix(base + (uint64_t)i * 0x9e3779b97f4a7c15ULL) * 0x1p-64;  // [-0.5, 0.5)
}
static inline uint64_t colbase(int j) { return mix(0x1234567ULL + (uint64_t)j * 0xd1342543de82ef95ULL); }

typedef struct { int n, t, nt, mode; double *a; const double *x; double *r, *rowsum; } job_t;

static DWORD WINAPI worker(LPVOID p) {
    job_t *w = p;
    int n = w->n;
    for (int j = w->t; j < n; j += w->nt) {
        uint64_t b = colbase(j);
        if (w->mode == 0) {
            double *c = w->a + (size_t)j * n;
            for (int i = 0; i < n; i++) c[i] = elem(b, i);
        } else {
            double xj = w->x[j];
            for (int i = 0; i < n; i++) {
                double e = elem(b, i);
                w->r[i] += e * xj;
                w->rowsum[i] += fabs(e);
            }
        }
    }
    return 0;
}
static void run_jobs(job_t *jobs, int nt) {
    if (nt == 1) { worker(&jobs[0]); return; }
    HANDLE h[64] = {0};
    for (int t = 0; t < nt; t++)
        if (!(h[t] = CreateThread(NULL, 0, worker, &jobs[t], 0, NULL))) worker(&jobs[t]);   // no thread: do it here
    for (int t = 0; t < nt; t++) if (h[t]) { WaitForSingleObject(h[t], INFINITE); CloseHandle(h[t]); }
}
static void generate(int n, double *a, double *x, int nt) {
    job_t jobs[64];
    for (int t = 0; t < nt; t++) jobs[t] = (job_t){ n, t, nt, 0, a, NULL, NULL, NULL };
    run_jobs(jobs, nt);
    uint64_t bb = colbase(n);
    for (int i = 0; i < n; i++) x[i] = elem(bb, i);
}
// HPL scaled residual: ||Ax-b||_oo / (eps * (||A||_oo ||x||_oo + ||b||_oo) * n); passes if < 16
static double residual(int n, const double *x, int nt) {
    job_t jobs[64];
    double *buf = calloc((size_t)n * 2 * nt, sizeof(double));
    if (!buf) return INFINITY;
    for (int t = 0; t < nt; t++)
        jobs[t] = (job_t){ n, t, nt, 1, NULL, x, buf + (size_t)2 * t * n, buf + (size_t)(2 * t + 1) * n };
    run_jobs(jobs, nt);
    double rn = 0, an = 0, xn = 0, bn = 0; int bad = 0;
    uint64_t bb = colbase(n);
    for (int i = 0; i < n; i++) {
        double r = 0, s = 0, b = elem(bb, i);
        for (int t = 0; t < nt; t++) { r += jobs[t].r[i]; s += jobs[t].rowsum[i]; }
        if (!isfinite(r) || !isfinite(x[i])) bad = 1;
        rn = fmax(rn, fabs(r - b)); an = fmax(an, s); xn = fmax(xn, fabs(x[i])); bn = fmax(bn, fabs(b));
    }
    free(buf);
    return bad ? INFINITY : rn / (DBL_EPSILON / 2 * (an * xn + bn) * n);
}
// Bit-exact fingerprint of the factorized matrix and the solution: a stable CPU gives the
// same bits every time, so even an error far too small for the residual to notice shows up.
static uint64_t hash_run(const double *v, int n, uint64_t h) {
    for (int i = 0; i < n; i++) { uint64_t u; memcpy(&u, &v[i], 8); h = (h ^ u) * 0x9e3779b97f4a7c15ULL; h ^= h >> 29; }
    return mix(h);
}
typedef struct { const double *a; int n, t, nt; uint64_t h; } hash_t;
static DWORD WINAPI hash_worker(LPVOID p) {
    hash_t *w = p;
    for (int j = w->t; j < w->n; j += w->nt) w->h += hash_run(w->a + (size_t)j * w->n, w->n, mix(j + 1));
    return 0;
}
static uint64_t fingerprint(int n, const double *a, const double *x, int nt) {
    hash_t jobs[64]; HANDLE h[64] = {0}; uint64_t sum = hash_run(x, n, 12345);
    for (int t = 0; t < nt; t++) {
        jobs[t] = (hash_t){ a, n, t, nt, 0 };
        if (nt == 1 || !(h[t] = CreateThread(NULL, 0, hash_worker, &jobs[t], 0, NULL))) hash_worker(&jobs[t]);
    }
    for (int t = 0; t < nt; t++) { if (h[t]) { WaitForSingleObject(h[t], INFINITE); CloseHandle(h[t]); } sum += jobs[t].h; }
    return sum;
}

// ---- live progress: dgetrf fills the pivot array one column block at a time from column 0
// to n-1. Once block k+1 has its pivots, the matrix update of block k is finished, so a
// read-only look at the array gives the true progress without slowing the benchmark down.
// The block width depends on the CPU kernel OpenBLAS picked, so it is measured: the pivots of
// the first block appear quickly, then nothing happens until the first big update is done.
typedef struct { volatile int *piv; int n; double t0; volatile LONG stop; } watch_t;

static DWORD WINAPI watcher(LPVOID p) {
    watch_t *w = p;
    if (g_all & ~g_mask) SetThreadAffinityMask(GetCurrentThread(), g_all & ~g_mask);
    int c = 0, seen = 0, block = 0, lastd = 0;
    double changed = 0, lt = 0, lf = 0, total = 2.0 / 3.0 * pow(w->n, 3);
    while (!w->stop) {
        Sleep(1);
        while (c < w->n && w->piv[c]) c++;
        if (c >= w->n) break;
        double t = now() - w->t0;
        if (!block) {
            if (c != seen) { seen = c; changed = t; continue; }
            // a pause much longer than the time it took to get here: the first update is running
            if (c == 0 || t - changed < 0.005 || t - changed < 3 * changed) continue;
            block = c;
            lt = changed;
            printf("{\"e\":\"block\",\"b\":%d}\n", block); emit();
        }
        int d = (c / block - 1) * block;                  // finished columns
        if (d <= lastd) continue;
        lastd = d;                                        // measure only at the moment a block finishes
        double left = (double)(w->n - d) / w->n, f = 1 - left * left * left;
        if (t - lt < 0.15) continue;
        printf("{\"e\":\"prog\",\"t\":%.3f,\"f\":%.4f,\"gf\":%.1f}\n", t, f, (f - lf) * total / (t - lt) / 1e9);
        emit();
        lt = t; lf = f;
    }
    return 0;
}

static int lowest_bit(DWORD_PTR m) { unsigned long i = 0; _BitScanForward64(&i, (unsigned long long)m); return (int)i; }

static void detect_cores(void) {
    DWORD_PTR pm; GetProcessAffinityMask(GetCurrentProcess(), &pm, &g_all);
    DWORD len = 0; GetLogicalProcessorInformation(NULL, &len);
    SYSTEM_LOGICAL_PROCESSOR_INFORMATION *b = malloc(len);
    if (GetLogicalProcessorInformation(b, &len))
        for (DWORD i = 0; i < len / sizeof *b && g_cores < 64; i++)
            if (b[i].Relationship == RelationProcessorCore) {
                DWORD_PTR first = b[i].ProcessorMask & (~b[i].ProcessorMask + 1);
                g_mask |= first; g_lp[g_cores++] = lowest_bit(first);
            }
    free(b);
    if (!g_cores) { g_cores = 1; g_mask = 1; }
}

static void pin_all_threads(DWORD_PTR mask) {
    HANDLE s = CreateToolhelp32Snapshot(TH32CS_SNAPTHREAD, 0);
    THREADENTRY32 te = { .dwSize = sizeof te };
    DWORD pid = GetCurrentProcessId();
    if (s == INVALID_HANDLE_VALUE) return;
    for (BOOL ok = Thread32First(s, &te); ok; ok = Thread32Next(s, &te))
        if (te.th32OwnerProcessID == pid) {
            HANDLE h = OpenThread(THREAD_SET_INFORMATION | THREAD_QUERY_INFORMATION, FALSE, te.th32ThreadID);
            if (h) { SetThreadAffinityMask(h, mask); CloseHandle(h); }
        }
    CloseHandle(s);
}

static void flip_bit(double *a, int n) { uint64_t u; double *p = a + (size_t)n * 9 + 7; memcpy(&u, p, 8); u ^= 1 << 12; memcpy(p, &u, 8); }

enum { FORMAT = 1 };

static int fail(const char *msg) { printf("{\"e\":\"error\",\"msg\":\"%s\"}\n", msg); emit(); return 2; }

int main(int argc, char **argv) {
    int n = 20000, cn = 4000; const char *fault = "";
    for (int i = 1; i + 1 < argc; i += 2) {
        if (!strcmp(argv[i], "--n")) n = atoi(argv[i + 1]);
        else if (!strcmp(argv[i], "--core-n")) cn = atoi(argv[i + 1]);
        else if (!strcmp(argv[i], "--fault")) fault = argv[i + 1];   // test hook: big | small | coreK | crash
    }
    if (n < 1000 || n > 100000 || cn < 500 || cn > 20000) return fail("args");
    SetErrorMode(SEM_FAILCRITICALERRORS | SEM_NOGPFAULTERRORBOX);
    SetThreadExecutionState(ES_CONTINUOUS | ES_SYSTEM_REQUIRED);
    timeBeginPeriod(1);
    detect_cores();

    // ---- load OpenBLAS: one thread per physical core
    char nt[16]; snprintf(nt, sizeof nt, "%d", g_cores);
    _putenv_s("OPENBLAS_NUM_THREADS", nt); SetEnvironmentVariableA("OPENBLAS_NUM_THREADS", nt);
    SetProcessAffinityMask(GetCurrentProcess(), g_mask);
    static wchar_t dll[32768 + 16];   // the install folder may be a long path
    DWORD len = GetModuleFileNameW(NULL, dll, 32768);
    wchar_t *slash = len && len < 32768 ? wcsrchr(dll, L'\\') : NULL;
    if (!slash) return fail("dll");
    wcscpy(slash + 1, L"libopenblas.dll");
    HMODULE h = LoadLibraryExW(dll, NULL, LOAD_WITH_ALTERED_SEARCH_PATH);
    if (!h) return fail("dll");
    p_getrf = (dgetrf_t)(void*)GetProcAddress(h, "dgetrf_");
    p_getrs = (dgetrs_t)(void*)GetProcAddress(h, "dgetrs_");
    p_setnt = (setnt_t)(void*)GetProcAddress(h, "openblas_set_num_threads");
    str_t core = (str_t)(void*)GetProcAddress(h, "openblas_get_corename");
    str_t cfg = (str_t)(void*)GetProcAddress(h, "openblas_get_config");
    if (!p_getrf || !p_getrs || !p_setnt || !core || !cfg) return fail("dll");
    p_setnt(g_cores);
    char ver[32] = ""; sscanf(cfg(), "%*s %31s", ver);
    // fmt: version of the test matrix and fingerprint. Raise it whenever either changes, so the
    // app does not compare the new results with old ones. groups: processor groups (>64 threads)
    printf("{\"e\":\"info\",\"fmt\":%d,\"groups\":%u,\"lib\":\"OpenBLAS %s\",\"kernel\":\"%s\",\"lp\":[",
           FORMAT, (unsigned)GetActiveProcessorGroupCount(), ver, core());
    for (int i = 0; i < g_cores; i++) printf("%s%d", i ? "," : "", g_lp[i]);
    printf("]}\n"); emit();

    MEMORYSTATUSEX ms = { .dwLength = sizeof ms }; GlobalMemoryStatusEx(&ms);
    size_t bytes = (size_t)n * n * 8, cbytes = (size_t)cn * cn * 8;
    if (bytes + (1ULL << 30) > ms.ullAvailPhys) return fail("memory");
    double *a = VirtualAlloc(NULL, bytes > cbytes ? bytes : cbytes, MEM_RESERVE | MEM_COMMIT, PAGE_READWRITE);
    int m = n > cn ? n : cn;
    double *x = malloc((size_t)m * 8); int *piv = calloc(m, sizeof(int));
    if (!a || !x || !piv) return fail("memory");
    int one = 1, info = 0, info2 = 0;

    // ---- 1) all-core LINPACK, one solve
    printf("{\"e\":\"phase\",\"p\":\"gen\"}\n"); emit();
    { int w = 1500; generate(w, a, x, 1); p_getrf(&w, &w, a, &w, piv, &info); memset(piv, 0, (size_t)m * sizeof(int)); }  // start the thread pool
    generate(n, a, x, g_cores);
    if (!strcmp(fault, "big")) a[(size_t)n * (n / 2) + n / 3] += 1e3;
    if (!strcmp(fault, "small")) flip_bit(a, n);
    if (g_all != g_mask) { SetProcessAffinityMask(GetCurrentProcess(), g_all); pin_all_threads(g_mask); }
    printf("{\"e\":\"phase\",\"p\":\"lu\"}\n"); emit();
    watch_t w = { piv, n, now(), 0 };
    HANDLE wt = CreateThread(NULL, 0, watcher, &w, 0, NULL);   // optional: no progress if it fails
    double t0 = now();
    p_getrf(&n, &n, a, &n, piv, &info);
    p_getrs("N", &n, &one, a, &n, piv, x, &n, &info2);
    double sec = now() - t0;
    w.stop = 1; if (wt) { WaitForSingleObject(wt, INFINITE); CloseHandle(wt); }
    double gf = (2.0 / 3.0 * n * n * (double)n + 1.5 * n * (double)n) / sec / 1e9;
    printf("{\"e\":\"lu\",\"sec\":%.3f,\"gf\":%.2f}\n{\"e\":\"phase\",\"p\":\"verify\"}\n", sec, gf); emit();
    double res = residual(n, x, g_cores);
    printf("{\"e\":\"verify\",\"res\":%.6g,\"info\":%d,\"hash\":\"%016llx\"}\n", finite_or(res), info ? info : info2, (unsigned long long)fingerprint(n, a, x, g_cores)); emit();
    if (!strcmp(fault, "crash")) RaiseException(EXCEPTION_ACCESS_VIOLATION, EXCEPTION_NONCONTINUABLE, 0, NULL);

    // ---- 2) the same small solve on each core alone (highest boost clock); all answers must match bit for bit
    printf("{\"e\":\"phase\",\"p\":\"cores\"}\n"); emit();
    p_setnt(1);
    for (int k = 0; k < g_cores; k++) {
        SetThreadAffinityMask(GetCurrentThread(), (DWORD_PTR)1 << g_lp[k]);
        printf("{\"e\":\"core0\",\"i\":%d}\n", k); emit();
        generate(cn, a, x, 1);
        if (!strncmp(fault, "core", 4) && atoi(fault + 4) == k) flip_bit(a, cn);
        t0 = now();
        p_getrf(&cn, &cn, a, &cn, piv, &info);
        p_getrs("N", &cn, &one, a, &cn, piv, x, &cn, &info2);
        sec = now() - t0;
        gf = (2.0 / 3.0 * cn * cn * (double)cn + 1.5 * cn * (double)cn) / sec / 1e9;
        res = residual(cn, x, 1);
        printf("{\"e\":\"core\",\"i\":%d,\"sec\":%.3f,\"gf\":%.2f,\"res\":%.6g,\"info\":%d,\"hash\":\"%016llx\"}\n", k, sec, gf, finite_or(res), info ? info : info2, (unsigned long long)fingerprint(cn, a, x, 1)); emit();
    }
    printf("{\"e\":\"done\"}\n"); emit();
    ExitProcess(0);
}
