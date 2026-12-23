import { useState, type FormEvent } from 'react'
import { date, money, statuses, useApi, type OrderPage } from './api'

export function Orders() {
  const [filters, setFilters] = useState('')
  const [page, setPage] = useState(1)
  const { data, error, loading } = useApi<OrderPage>(`/api/orders?page=${page}${filters}`)

  function search(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const query = new URLSearchParams()
    for (const [name, value] of new FormData(event.currentTarget)) if (value) query.set(name, String(value))
    setFilters(query.size ? `&${query}` : '')
    setPage(1)
  }

  return (
    <>
      <h1>Orders</h1>
      <form onSubmit={search} onReset={() => { setFilters(''); setPage(1) }}>
        <label>Customer starts with<input name="customer" maxLength={100} /></label>
        <label>Status
          <select name="status"><option value="">Any</option>{statuses.map((s) => <option key={s}>{s}</option>)}</select>
        </label>
        <label>From<input type="date" name="from" /></label>
        <label>To<input type="date" name="to" /></label>
        <button>Search</button>
        <button type="reset">Clear</button>
      </form>

      {error && <p role="alert">{error}</p>}
      {data?.orders.length === 0 && <p>No orders match these filters.</p>}
      {data && data.orders.length > 0 && (
        <div className="scroll" aria-busy={loading}>
          <table>
            <thead><tr><th>Order</th><th>Customer</th><th>Date</th><th>Status</th><th className="number">Total</th></tr></thead>
            <tbody>
              {data.orders.map((o) => (
                <tr key={o.id}>
                  <td><a href={`#/orders/${o.id}`}>{o.id}</a></td>
                  <td>{o.customer}</td>
                  <td>{date(o.orderDate)}</td>
                  <td><span className={`status ${o.status}`}>{o.status}</span></td>
                  <td className="number">{money(o.total)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      <div className="pager">
        <button disabled={page === 1 || loading} onClick={() => setPage(page - 1)}>Previous</button>
        <span aria-live="polite">Page {page}</span>
        <button disabled={!data?.hasNext || loading} onClick={() => setPage(page + 1)}>Next</button>
      </div>
    </>
  )
}
