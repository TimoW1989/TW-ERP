/*
 * Berichtigt libfaketime für die Uhrentests (tools/uhr.mjs, nur Linux). Dessen Fassung von pthread_cond_timedwait gibt sofort EAGAIN zurück, wenn gerade
 * ein anderer Thread eine Bedingung anlegt. In .NET endet dann ein Warten mit Frist zu früh, als wäre die Frist um: Dazu passt, dass MSBuild
 * nach Sekunden mit „failed to start up within 900000ms“ abbrach. Ob es wirkt, misst „uhr.mjs pruefen“ in jedem Lauf. Hier gehen diese Aufrufe unmittelbar an die C-Bibliothek.
 * Fristen nach der verstellten Uhr werden dabei zurückgerechnet; die der laufenden Uhr zählen ab dem Start des Rechners und sind an ihrer Größe zu erkennen.
 *
 *   cc -shared -fPIC -O2 -Wall -Werror -o libuhrwarten.so tools/uhr-warten.c
 */
#define _GNU_SOURCE
#include <dlfcn.h>
#include <pthread.h>
#include <stdlib.h>
#include <time.h>

typedef int (*anlegen_t)(pthread_cond_t *, const pthread_condattr_t *);
typedef int (*abbauen_t)(pthread_cond_t *);
typedef int (*warten_t)(pthread_cond_t *, pthread_mutex_t *, const struct timespec *);

/* Ausdrücklich aus der C-Bibliothek; RTLD_NEXT fände wieder die Fassung von libfaketime. */
static void *echt(const char *name) {
  void *c = dlopen("libc.so.6", RTLD_LAZY | RTLD_NOLOAD);
  void *f = c ? dlsym(c, name) : NULL;
  if (!f) abort();
  return f;
}

int pthread_cond_init(pthread_cond_t *bedingung, const pthread_condattr_t *angaben) {
  static anlegen_t f;
  if (!f) f = (anlegen_t)echt("pthread_cond_init");
  return f(bedingung, angaben);
}

int pthread_cond_destroy(pthread_cond_t *bedingung) {
  static abbauen_t f;
  if (!f) f = (abbauen_t)echt("pthread_cond_destroy");
  return f(bedingung);
}

int pthread_cond_timedwait(pthread_cond_t *bedingung, pthread_mutex_t *sperre, const struct timespec *bis) {
  static warten_t f;
  static time_t versatz;
  warten_t g = __atomic_load_n(&f, __ATOMIC_ACQUIRE);
  if (!g) {
    const char *s = getenv("TW_UHR_VERSATZ");
    versatz = s ? (time_t)atoll(s) : 0;
    g = (warten_t)echt("pthread_cond_timedwait");
    __atomic_store_n(&f, g, __ATOMIC_RELEASE);
  }
  struct timespec wirklich = *bis;
  if (wirklich.tv_sec > 1000000000) wirklich.tv_sec -= versatz;
  return g(bedingung, sperre, &wirklich);
}
