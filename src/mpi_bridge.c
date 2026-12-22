/* Thin Linux adapter. The scheduling and test logic stay in C#. */
#include <mpi.h>
int pdc_init(void) { return MPI_Init(0, 0); }
int pdc_rank(void) { int n; MPI_Comm_rank(MPI_COMM_WORLD, &n); return n; }
int pdc_size(void) { int n; MPI_Comm_size(MPI_COMM_WORLD, &n); return n; }
int pdc_send(const unsigned char *bytes, int n, int dest, int tag) {
    return MPI_Send(bytes, n, MPI_BYTE, dest, tag, MPI_COMM_WORLD);
}
int pdc_length(int from, int tag) {
    MPI_Status status; int n;
    if (MPI_Probe(from, tag, MPI_COMM_WORLD, &status) != MPI_SUCCESS) return -1;
    return MPI_Get_count(&status, MPI_BYTE, &n) == MPI_SUCCESS ? n : -1;
}
int pdc_receive(unsigned char *bytes, int n, int from, int tag) {
    return MPI_Recv(bytes, n, MPI_BYTE, from, tag, MPI_COMM_WORLD, MPI_STATUS_IGNORE);
}
int pdc_finalize(void) { return MPI_Finalize(); }
