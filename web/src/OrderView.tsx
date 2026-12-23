import { date, money, useApi, type OrderDetails } from './api'

export function OrderView({ id }: { id: string }) {
  const { data: order, error } = useApi<OrderDetails>(`/api/orders/${id}`)
  return (
    <>
      <p><a href="#/">Back to orders</a></p>
      <h1>Order {id}</h1>
      {error && <p role="alert">{error}</p>}
      {order && (
        <>
          <p>{order.customer}, {date(order.orderDate)} <span className={`status ${order.status}`}>{order.status}</span></p>
          <div className="scroll">
            <table>
              <thead><tr><th>Product</th><th className="number">Quantity</th><th className="number">Unit price</th><th className="number">Line total</th></tr></thead>
              <tbody>
                {order.lines.map((l) => (
                  <tr key={l.lineNo}>
                    <td>{l.product}</td>
                    <td className="number">{l.quantity}</td>
                    <td className="number">{money(l.unitPrice)}</td>
                    <td className="number">{money(l.lineTotal)}</td>
                  </tr>
                ))}
              </tbody>
              <tfoot><tr><th colSpan={3}>Total</th><td className="number">{money(order.total)}</td></tr></tfoot>
            </table>
          </div>
        </>
      )}
    </>
  )
}
