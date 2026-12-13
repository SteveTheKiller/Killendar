/* Force-included by build-libe_sqlcipher.sh. Built on a current distribution, these two calls
   would bind to glibc 2.38 and the library would not load on Ubuntu 22.04 or Debian 12. The
   older versions of both do the same job for SQLite, so bind those instead. What is left needs
   glibc 2.34. */
__asm__(".symver fmod, fmod@GLIBC_2.2.5");
__asm__(".symver __isoc23_strtol, strtol@GLIBC_2.2.5");
