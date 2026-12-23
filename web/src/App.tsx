import { useEffect, useState } from 'react'
import { Orders } from './Orders'
import { OrderView } from './OrderView'
import { Sales } from './Sales'

function useHash() {
  const [hash, setHash] = useState(location.hash)
  useEffect(() => {
    const update = () => setHash(location.hash)
    addEventListener('hashchange', update)
    return () => removeEventListener('hashchange', update)
  }, [])
  return hash
}

export default function App() {
  const hash = useHash()
  const orderId = hash.match(/^#\/orders\/(\d+)$/)?.[1]
  const sales = hash === '#/sales'
  return (
    <>
      <header>
        <strong>Order Desk</strong>
        <nav>
          <a href="#/" aria-current={!sales ? 'page' : undefined}>Orders</a>
          <a href="#/sales" aria-current={sales ? 'page' : undefined}>Sales report</a>
        </nav>
      </header>
      <main>
        {sales && <Sales />}
        {orderId && <OrderView id={orderId} />}
        {/* Hidden, not removed, so filters and page survive a visit to an order. */}
        <div hidden={sales || !!orderId}><Orders /></div>
      </main>
      <footer>Independent demo with invented data.</footer>
    </>
  )
}
